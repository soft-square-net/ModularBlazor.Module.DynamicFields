using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>The body tree's fields: sections in sections, and the schema.org property a child rule fills.</summary>
public class BodyTreeTests
{
    private static FieldDraft Starter(string key) => StarterFields.Find(key)!.Draft;

    [Fact]
    public void ASectionHoldsSectionsPinnedToItsOwnVersion()
    {
        var blocks = StarterFields.All.Where(f => f.Key.StartsWith("block.") && f.Key is not ("block.section" or "block.body"))
            .ToDictionary(f => f.Key, _ => 1);
        var section = FieldDefinition.Create("block.section", Starter("block.section"), "author-1", Now);

        var v1 = section.Publish(blocks, "author-1", Now).Snapshot;
        v1.Children.ShouldContain(new PinnedChild("block.section", 1, 0, null));

        section.EditDraft(Starter("block.section") with { Title = "Part" }, Now);
        section.Publish(new Dictionary<string, int>(blocks) { ["block.section"] = 1 }, "author-1", Now)
            .Snapshot.Children.ShouldContain(c => c.FieldKey == "block.section" && c.Version == 2);
    }

    [Fact]
    public void NestedSectionsValidate()
    {
        var blocks = StarterFields.All.Where(f => f.Key.StartsWith("block.") && f.Key is not ("block.section" or "block.body"))
            .ToDictionary(f => f.Key, _ => 1);
        var paragraph = Publish("block.paragraph", Starter("block.paragraph"), new Dictionary<string, int>());
        var section = Publish("block.section", Starter("block.section"), blocks);
        var body = Publish("block.body", Starter("block.body"), new Dictionary<string, int>(blocks) { ["block.section"] = 1 });
        var all = new[] { paragraph, section, body }.ToDictionary(s => s.Key);
        FieldSnapshot? Resolve(string key, int version) => all.GetValueOrDefault(key) is { } s && s.Version == version ? s : null;

        var tree = Node("block.body", "{}", "{}",
            Node("block.section", """{ "heading": "Background", "anchor": "background" }""", "{}",
                Node("block.section", """{ "heading": "Earlier" }""", "{}",
                    Node("block.paragraph", """{ "text": "<p>Long ago</p>" }"""))));

        // Not a root, so only that one issue.
        ContentTreeValidator.Validate(tree, Resolve).Select(i => i.Message).ShouldBe(["Field 'block.body' cannot be a post's root."]);
    }

    [Fact]
    public void AChildRuleFillsAPropertyOfTheParentsType()
    {
        var news = NewsPost() with { Children = [new ChildRule("block.body", 1, 1, "articleBody")] };
        FieldRules.Check("post.news", news).Children[0].SchemaProperty.ShouldBe("articleBody");

        var page = news with { SchemaType = "WebPage", CanBeRoot = true };
        Should.Throw<DomainException>(() => FieldRules.Check("page.x", page)).Message.ShouldContain("use 'text'");
        FieldRules.Check("page.x", page with { Children = [new ChildRule("block.body", 1, 1, "text"), new ChildRule("block.link", SchemaProperty: "relatedLink")] })
            .Children.Select(c => c.SchemaProperty).ShouldBe(["text", "relatedLink"]);

        Should.Throw<DomainException>(() => FieldRules.Check("post.news", news with { Children = [new ChildRule("block.body", SchemaProperty: "headline")] }));
        Should.Throw<DomainException>(() => FieldRules.Check("post.news", news with { Children = [new ChildRule("block.x", SchemaProperty: "relatedLink")] }));
    }

    [Fact]
    public void ThePinnedChildKeepsItsSchemaProperty()
    {
        var news = WithUrlPrefix("post.news", NewsPost() with { Children = [new ChildRule("block.body", 1, 1, "articleBody")] });
        Publish("post.news", news, new Dictionary<string, int> { ["block.body"] = 4 })
            .Children.ShouldBe([new PinnedChild("block.body", 4, 1, 1, "articleBody")]);
    }

    [Fact]
    public void StarterPostsCarryTheSeoValuesInTheirSeoGroup()
    {
        string[] seo = ["seoTitle", "ogTitle", "ogDescription", "ogImage", "xTitle", "xDescription", "xImage", "noindex", "canonical",
            "keywordLinks", "keywordLinkExceptions", "cornerstone", "relatedPinned", "relatedHidden"];
        foreach (var post in StarterFields.All.Where(f => f.Draft.CanBeRoot))
        {
            var checkedDraft = FieldRules.Check(post.Key, post.Draft);
            foreach (var key in seo)
                checkedDraft.Properties.ShouldContain(p => p.Key == key && p.Group == "seo" && !p.Required && p.SchemaProperty == null, $"{post.Key}.{key}");
        }
        var news = StarterFields.Find("post.news")!.Draft.Properties;
        news.Single(p => p.Key == "ogImage").Kind.ShouldBe(PropertyKind.Asset);
        news.Single(p => p.Key == "canonical").Kind.ShouldBe(PropertyKind.Url);
        news.Single(p => p.Key == "noindex").Kind.ShouldBe(PropertyKind.Boolean);
        news.Single(p => p.Key == "relatedPinned").ShouldSatisfyAllConditions(p => p.Multiple.ShouldBeTrue(), p => p.Translatable.ShouldBe(false));
    }
}
