using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Content;

/// <summary>
/// <c>POST /content/validate-partial</c> (proposal #24): the same issues and warnings as a full check, for random trees
/// of the sample and starter kinds and random single-node edits, with each engine; stubs, the store and its limits.
/// </summary>
public class PartialValidateTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- the fields --------------------------------------------------------------------------------------------------

    private static FieldDefinition Define(string key, FieldDraft draft)
    {
        var definition = FieldDefinition.Create(key, WithUrlPrefix(key, draft), "author-1", Now);
        definition.Publish(draft.Children.Select(c => c.FieldKey).Distinct().ToDictionary(k => k, _ => 1), "author-1", Now);
        return definition;
    }

    private static readonly IReadOnlyList<FieldDefinition> SampleFields =
        [Define("block.paragraph", Paragraph()), Define("block.image", Image()), Define("post.news", NewsPost())];

    private static readonly IReadOnlyList<FieldDefinition> StarterFieldSet =
        [.. StarterFields.All.Select(f => Define(f.Key, f.Draft))];

    // ---- the handlers ------------------------------------------------------------------------------------------------

    private sealed class Handlers
    {
        public required ValidateContentHandler Full { get; init; }
        public required ValidatePartialHandler Partial { get; init; }
        public required CheckedSubtrees Store { get; init; }
    }

    private static Handlers For(IReadOnlyList<FieldDefinition> definitions, IContentValidator validator, string tenant = "t-partial",
        int capacity = CheckedSubtrees.DefaultCapacity, CheckedSubtrees? store = null)
    {
        var read = Substitute.For<IReadRepository<FieldDefinition>>();
        read.ListAsync(Arg.Any<FieldsByKeysSpec>(), Arg.Any<CancellationToken>()).Returns(_ => [.. definitions]);
        var lookups = Substitute.For<ILookupClient>();
        lookups.ResolveAsync(default!, default!, default, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<LookupItem>>([]));
        var users = Substitute.For<IUserNames>();
        users.ResolveAsync(default!, default).ReturnsForAnyArgs(_ => Task.FromResult<IReadOnlyList<UserDisplayName>>([]));
        var context = new TestTenant(tenant);
        store ??= new CheckedSubtrees(capacity);
        var options = Options.Create(new DynamicFieldsOptions());
        return new Handlers
        {
            Full = new ValidateContentHandler(read, lookups, users, validator, context),
            Partial = new ValidatePartialHandler(read, lookups, users, validator, context, store, options),
            Store = store
        };
    }

    public static TheoryData<string> Engines() => ["legacy", "schema"];

    private static IContentValidator Engine(string name) => name == "legacy" ? new LegacyContentValidator() : new SchemaContentValidator();

    private static async Task<ContentReport> FullAsync(Handlers h, ContentNode root, bool publish = false) =>
        (await h.Full.Handle(new ValidateContentQuery(root, publish), Ct)).Value;

    private static async Task<PartialContentReport> PartialAsync(Handlers h, PartialTree tree, bool publish = false) =>
        (await h.Partial.Handle(new ValidatePartialQuery(tree.Root, publish), Ct)).Value;

    private static string Key(ContentIssue i) =>
        $"{i.Path}|{i.Code}|{i.Message}|{string.Join(",", (i.Args ?? new Dictionary<string, string>()).OrderBy(a => a.Key, StringComparer.Ordinal).Select(a => $"{a.Key}={a.Value}"))}";

    private static void ShouldMatch(PartialContentReport partial, ContentReport full, string because)
    {
        partial.Missing.ShouldBeEmpty(because);
        partial.Valid.ShouldBe(full.Valid, because);
        partial.Issues.Select(Key).Order(StringComparer.Ordinal).ShouldBe(full.Issues.Select(Key).Order(StringComparer.Ordinal), because);
        partial.Warnings.Select(Key).Order(StringComparer.Ordinal).ShouldBe(full.Warnings.Select(Key).Order(StringComparer.Ordinal), because);
    }

    // ---- the property: partial == full -------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Random_single_node_edits_of_the_sample_kinds_give_the_full_checks_issues(string engine) =>
        await Property(SampleFields, ["post.news"], engine, seeds: 150);

    [Theory]
    [MemberData(nameof(Engines))]
    public async Task Random_single_node_edits_of_the_starter_kinds_give_the_full_checks_issues(string engine) =>
        await Property(StarterFieldSet, StarterFields.PostKinds, engine, seeds: 150);

    private static async Task Property(IReadOnlyList<FieldDefinition> definitions, IReadOnlyList<string> roots, string engine, int seeds)
    {
        var h = For(definitions, Engine(engine), tenant: $"t-{engine}-{roots.Count}");
        var byKey = definitions.ToDictionary(d => d.Key, d => d.GetVersion(1)!.Snapshot);
        for (var seed = 1; seed <= seeds; seed++)
        {
            var random = new Random(seed);
            var generator = new Trees(random, byKey);
            var before = generator.Post(roots[random.Next(roots.Count)]);

            // Primed: the first save sends the whole tree.
            var publish = seed % 5 == 0;
            ShouldMatch(await PartialAsync(h, PartialTree.Full(before), publish), await FullAsync(h, before, publish), $"seed {seed}, whole tree");

            // Then one node changes, and only what changed travels.
            var (after, edit) = generator.Edit(before);
            var request = PartialTree.Against(after, ContentHash.Subtrees(before).Values);
            var partial = await PartialAsync(h, request, publish);
            ShouldMatch(partial, await FullAsync(h, after, publish), $"seed {seed}, {edit}");
            partial.Hash.ShouldBe(ContentHash.Of(after));
        }
    }

    // ---- stubs and the store -----------------------------------------------------------------------------------------

    [Fact]
    public async Task Only_the_edited_node_and_its_ancestors_travel_in_full()
    {
        var h = For(SampleFields, new LegacyContentValidator());
        var before = Post();
        await PartialAsync(h, PartialTree.Full(before));

        var after = before with { Children = [before.Children![0], before.Children[1] with { Content = Json("""{ "asset": "asset_22" }""") }] };
        var request = PartialTree.Against(after, ContentHash.Subtrees(before).Values);

        request.Root.Hash.ShouldBeNull();
        request.Root.Children![0].Hash.ShouldBe(ContentHash.Of(before.Children[0]));
        request.Root.Children[1].Hash.ShouldBeNull();
        (await PartialAsync(h, request)).Valid.ShouldBeTrue();
    }

    [Fact]
    public async Task An_unchanged_tree_is_one_stub()
    {
        var h = For(SampleFields, new SchemaContentValidator());
        var post = Post(Node("block.paragraph", """{ "text": 5 }"""));
        var first = await PartialAsync(h, PartialTree.Full(post));

        var again = await PartialAsync(h, new PartialTree(PartialNode.Stub(first.Hash!)));

        ShouldMatch(again, await FullAsync(h, post), "a stub root");
        again.Issues.ShouldContain(i => i.Path == "/children/0/content/text");
    }

    [Fact]
    public async Task A_stub_DynamicFields_does_not_have_is_missing_and_nothing_is_checked()
    {
        var h = For(SampleFields, new LegacyContentValidator());
        var tree = new PartialTree(new PartialNode("post.news", 1, Json("""{ "headline": "x" }"""), null,
            [PartialNode.Stub(new string('a', 64)), new PartialNode("block.paragraph", 1, Json("""{ "text": "y" }"""))]));

        var report = await PartialAsync(h, tree);

        report.Valid.ShouldBeFalse();
        report.Missing.ShouldBe(["/children/0"]);
        report.Issues.ShouldBeEmpty();
        report.Hash.ShouldBeNull();
    }

    [Fact]
    public async Task One_tenants_subtrees_are_not_another_tenants()
    {
        var store = new CheckedSubtrees(100);
        var a = For(SampleFields, new LegacyContentValidator(), tenant: "t-a", store: store);
        var b = For(SampleFields, new LegacyContentValidator(), tenant: "t-b", store: store);
        var first = await PartialAsync(a, PartialTree.Full(Post()));

        (await PartialAsync(b, new PartialTree(PartialNode.Stub(first.Hash!)))).Missing.ShouldBe([""]);
        (await PartialAsync(a, new PartialTree(PartialNode.Stub(first.Hash!)))).Missing.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_store_keeps_at_most_its_capacity_and_none_at_zero()
    {
        var bounded = For(SampleFields, new LegacyContentValidator(), capacity: 2);
        await PartialAsync(bounded, PartialTree.Full(Post()));
        bounded.Store.Count.ShouldBe(2);

        var none = For(SampleFields, new LegacyContentValidator(), capacity: 0);
        var first = await PartialAsync(none, PartialTree.Full(Post()));
        first.Valid.ShouldBeTrue();
        (await PartialAsync(none, new PartialTree(PartialNode.Stub(first.Hash!)))).Missing.ShouldBe([""]);
    }

    [Fact]
    public async Task A_nodes_values_are_checked_once_per_hash()
    {
        var counting = new Counting(new LegacyContentValidator());
        var h = For(SampleFields, counting);
        var before = Post();
        await PartialAsync(h, PartialTree.Full(before));
        counting.Values.ShouldBe(3);

        var after = before with { Content = Json("""{ "headline": "Another headline" }""") };
        await PartialAsync(h, PartialTree.Against(after, ContentHash.Subtrees(before).Values));
        counting.Values.ShouldBe(4); // the root only: its children are stubs, and their values' issues are kept
    }

    [Theory]
    [InlineData("", "", "")]
    [InlineData("/content/text", "", "/content/text")]
    [InlineData("/children/2/children/10/style/width/md", "/children/2/children/10", "/style/width/md")]
    [InlineData("/children/1/content/children/0", "/children/1", "/content/children/0")]
    [InlineData("/children", "", "/children")]
    [InlineData("/children/x", "", "/children/x")]
    [InlineData("/children/3", "/children/3", "")]
    public void A_pointer_splits_after_its_node(string path, string node, string after) =>
        ValidatePartialHandler.Split(path).ShouldBe((node, after));

    private sealed class Counting(IContentValidator inner) : IContentValidator
    {
        public int Values { get; private set; }

        public IReadOnlyList<ContentIssue> Validate(ContentNode root, Func<string, int, FieldSnapshot?> resolve, string? tenant = null) =>
            inner.Validate(root, resolve, tenant);

        public IReadOnlyList<ContentIssue> ValidateValues(FieldSnapshot field, JsonElement content, JsonElement style, string? tenant = null)
        {
            Values++;
            return inner.ValidateValues(field, content, style, tenant);
        }
    }

    // ---- random trees ------------------------------------------------------------------------------------------------

    /// <summary>Random posts of published fields, with good and bad values, and random single-node edits of them.</summary>
    private sealed class Trees(Random random, IReadOnlyDictionary<string, FieldSnapshot> fields)
    {
        private static readonly string?[] Ids = ["n1", "n2", "n3", " n4", "", null, null, null, null, null];

        private T Pick<T>(IReadOnlyList<T> items) => items[random.Next(items.Count)];

        private bool Chance(int percent) => random.Next(100) < percent;

        public ContentNode Post(string key) => Make(key, depth: 1);

        private ContentNode Make(string key, int depth)
        {
            var field = fields[key];
            var children = new List<ContentNode>();
            if (depth < 4)
                foreach (var rule in field.Children)
                {
                    var most = Math.Min(rule.Max ?? 3, 3);
                    var count = Chance(15) ? random.Next(0, most + 2) : random.Next(rule.Min, Math.Max(rule.Min, most) + 1);
                    for (var i = 0; i < count && fields.ContainsKey(rule.FieldKey); i++) children.Add(Make(rule.FieldKey, depth + 1));
                }
            if (Chance(8) && depth < 4) children.Add(Make(Pick(fields.Keys.ToList()), depth + 1)); // perhaps not allowed here
            Shuffle(children);
            return new ContentNode(key, Chance(3) ? 2 : 1, Content(field), Style(field), children.Count == 0 && Chance(50) ? null : children,
                Pick(Ids));
        }

        private void Shuffle(List<ContentNode> items)
        {
            for (var i = items.Count - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
        }

        private JsonElement Content(FieldSnapshot field)
        {
            if (Chance(4)) return Pick<JsonElement>([default, Json("[]"), Json("null")]);
            var content = new JsonObject();
            foreach (var p in field.Properties)
                if (Chance(70)) content[p.Key] = Value(p);
            if (Chance(10)) content["unknown"] = 1;
            return JsonSerializer.SerializeToElement(content);
        }

        private JsonNode? Value(FieldProperty p)
        {
            if (Chance(5)) return null;
            if (p.Multiple && !Chance(10))
                return new JsonArray([.. Enumerable.Range(0, random.Next(0, 3)).Select(_ => One(p))]);
            return One(p);
        }

        private JsonNode? One(FieldProperty p) => p.Kind switch
        {
            PropertyKind.Text or PropertyKind.RichText => Pick<JsonNode?>(["Short text", "", "  ", 7, new string('x', 400), "<p>Body</p>"]),
            PropertyKind.Integer or PropertyKind.Decimal => Pick<JsonNode?>([1, 2.5m, "3", -100, 1000, 0]),
            PropertyKind.Boolean => Pick<JsonNode?>([true, false, "yes"]),
            PropertyKind.Date => Pick<JsonNode?>(["2026-01-02", "2026-13-01", 3]),
            PropertyKind.DateTime => Pick<JsonNode?>(["2026-01-02T10:00:00Z", "2026-01-02T10:00", "x"]),
            PropertyKind.Url => Pick<JsonNode?>(["https://example.com/a", "ftp://example.com", 4]),
            PropertyKind.Choice => Pick<JsonNode?>([p.Options is { Count: > 0 } o ? o[0] : "a", "nope"]),
            PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term => Pick<JsonNode?>(["id_1", "", 3, "asset_9"]),
            PropertyKind.Embed => Pick<JsonNode?>(["https://www.youtube.com/watch?v=abc123", "not a url", ""]),
            PropertyKind.Lookup or PropertyKind.Reference => Pick<JsonNode?>([new JsonObject { ["key"] = "k1", ["text"] = "One" },
                new JsonObject { ["text"] = "no key" }, "k1"]),
            PropertyKind.User => Pick<JsonNode?>(["u-1", "", 9]),
            _ => "x"
        };

        private JsonElement Style(FieldSnapshot field)
        {
            if (Chance(20)) return Chance(50) ? default : Json("null");
            if (Chance(3)) return Json("\"wide\"");
            var style = new JsonObject();
            foreach (var s in field.Style)
            {
                if (!Chance(50)) continue;
                var good = s.Values.Count > 0 ? s.Values[random.Next(s.Values.Count)] : "token";
                style[s.Key] = s.Responsive && Chance(40)
                    ? new JsonObject { ["base"] = good, [Chance(80) ? "md" : "xxl"] = Chance(80) ? good : "bogus" }
                    : Chance(85) ? good : "bogus";
            }
            if (Chance(5)) style["unknown"] = "x";
            return JsonSerializer.SerializeToElement(style);
        }

        /// <summary>The tree with one node changed, and what was done.</summary>
        public (ContentNode Tree, string Edit) Edit(ContentNode root)
        {
            var all = new List<ContentNode>();
            void Collect(ContentNode n)
            {
                all.Add(n);
                foreach (var c in n.Children ?? []) if (c is not null) Collect(c);
            }
            Collect(root);
            var target = Pick(all);
            var field = fields.GetValueOrDefault(target.Field) ?? fields.Values.First();
            var (changed, edit) = random.Next(8) switch
            {
                0 => (target with { Content = Content(field) }, "new content"),
                1 when field.Properties.Count > 0 => (OneValue(target, field), "one value"),
                2 => (target with { Style = Style(field) }, "new style"),
                3 => (target with { NodeId = Pick(Ids) }, "new node id"),
                4 when target.Children is { Count: > 0 } children => (target with { Children = [.. children.Skip(1)] }, "a child removed"),
                5 when field.Children.Count > 0 && fields.ContainsKey(field.Children[0].FieldKey) =>
                    (target with { Children = [.. target.Children ?? [], Make(field.Children[0].FieldKey, depth: 3)] }, "a child added"),
                6 when target.Children is { Count: > 1 } children => (target with { Children = [.. children.AsEnumerable().Reverse()] }, "children moved"),
                7 => (target with { FieldVersion = target.FieldVersion == 1 ? 2 : 1 }, "another version"),
                _ => (target with { Content = Content(field) }, "new content")
            };
            return (Replace(root, target, changed), edit);
        }

        private ContentNode OneValue(ContentNode node, FieldSnapshot field)
        {
            var content = node.Content.ValueKind == JsonValueKind.Object ? JsonObject.Create(node.Content)!.DeepClone().AsObject() : [];
            var p = Pick(field.Properties);
            content[p.Key] = Value(p);
            return node with { Content = JsonSerializer.SerializeToElement(content) };
        }

        private static ContentNode Replace(ContentNode node, ContentNode target, ContentNode with)
        {
            if (ReferenceEquals(node, target)) return with;
            if (node.Children is null) return node;
            var children = node.Children.Select(c => c is null ? null! : Replace(c, target, with)).ToList();
            return children.SequenceEqual(node.Children, ReferenceEqualityComparer.Instance) ? node : node with { Children = children };
        }
    }
}
