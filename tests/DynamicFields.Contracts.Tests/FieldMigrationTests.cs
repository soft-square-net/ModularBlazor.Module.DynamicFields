using System.Text.Json;
using soft.square.net.DynamicFields.Contracts;

namespace soft.square.net.DynamicFields.Contracts.Tests;

/// <summary>
/// The pure apply function of field-version migrations (proposal #22): each operation, what it refuses and reports, the
/// tree walk, and that the same input always gives the same bytes and report.
/// </summary>
public sealed class FieldMigrationTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static FieldMigrationSpec Spec(params MigrationOp[] ops) => new(1, ops);

    private static string Run(FieldMigrationSpec spec, string content, out MigrationReport report)
    {
        var result = FieldMigration.Apply(spec, Json(content));
        report = result.Report;
        return result.Content.GetRawText();
    }

    [Fact]
    public void Rename_keeps_the_value_and_its_place()
    {
        Run(Spec(new MigrationOp("rename", From: "title", To: "headline")), """{"a":1,"title":"Hi","z":2}""", out var report)
            .ShouldBe("""{"a":1,"headline":"Hi","z":2}""");
        report.Changed.ShouldBeTrue();
        report.Changes.ShouldBe([new MigrationChange(0, "rename", "/content/title", "/content/headline")]);
        report.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Rename_of_a_nested_key_stays_in_its_object()
    {
        Run(Spec(new MigrationOp("rename", From: "image/alt", To: "image/altText")), """{"image":{"id":"f1","alt":"A cat"}}""", out _)
            .ShouldBe("""{"image":{"id":"f1","altText":"A cat"}}""");
    }

    [Fact]
    public void A_missing_value_is_no_change_and_no_warning()
    {
        var content = """{"a":1}""";
        Run(Spec(new MigrationOp("rename", From: "title", To: "headline"), new MigrationOp("drop", From: "x"), new MigrationOp("convert", From: "y", Kind: "text"),
            new MigrationOp("split", From: "s", Into: [new("p")], Separator: ","), new MigrationOp("move", From: "m", To: "n/o")), content, out var report).ShouldBe(content);
        report.ShouldBe(MigrationReport.None);
    }

    [Fact]
    public void Rename_or_move_onto_a_value_warns_and_leaves_both()
    {
        var content = """{"title":"T","headline":"H"}""";
        Run(Spec(new MigrationOp("rename", From: "title", To: "headline")), content, out var report).ShouldBe(content);
        report.Changed.ShouldBeFalse();
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.TargetTaken);
        report.Warnings.Single().Path.ShouldBe("/content/headline");
        report.Warnings.Single().Args!["from"].ShouldBe("title");
        report.Warnings.Single().Message.ShouldBe("'/content/headline' already holds a value, so 'title' was left where it is.");
    }

    [Fact]
    public void A_null_target_is_no_value()
    {
        Run(Spec(new MigrationOp("rename", From: "title", To: "headline")), """{"headline":null,"title":"T"}""", out _).ShouldBe("""{"headline":"T"}""");
    }

    [Fact]
    public void Move_goes_under_another_object_made_on_the_way()
    {
        Run(Spec(new MigrationOp("move", From: "seoTitle", To: "seo/title")), """{"seoTitle":"S","a":1}""", out var report).ShouldBe("""{"a":1,"seo":{"title":"S"}}""");
        report.Changes.Single().ShouldBe(new MigrationChange(0, "move", "/content/seoTitle", "/content/seo/title"));
        Run(Spec(new MigrationOp("move", From: "image/caption", To: "caption")), """{"image":{"id":"f","caption":"C"}}""", out _)
            .ShouldBe("""{"image":{"id":"f"},"caption":"C"}""");
    }

    [Fact]
    public void Move_under_a_value_that_is_not_an_object_warns()
    {
        var content = """{"a":"x","seo":"text"}""";
        Run(Spec(new MigrationOp("move", From: "a", To: "seo/title")), content, out var report).ShouldBe(content);
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.NotObject);
        report.Warnings.Single().Path.ShouldBe("/content/seo");
    }

    [Fact]
    public void SetDefault_fills_only_what_is_missing()
    {
        var spec = Spec(new MigrationOp("setDefault", To: "lang", Value: Json("\"ar\"")), new MigrationOp("setDefault", To: "meta/count", Value: Json("0")));
        Run(spec, """{"lang":"en"}""", out var report).ShouldBe("""{"lang":"en","meta":{"count":0}}""");
        report.Changes.ShouldBe([new MigrationChange(1, "setDefault", "/content/meta/count")]);
        Run(spec, """{"lang":null}""", out _).ShouldBe("""{"lang":"ar","meta":{"count":0}}""");
        Run(spec, "{}", out _).ShouldBe("""{"lang":"ar","meta":{"count":0}}""");
    }

    [Fact]
    public void Absent_content_counts_as_an_empty_object()
    {
        var result = FieldMigration.Apply(Spec(new MigrationOp("setDefault", To: "lang", Value: Json("\"ar\""))), default(JsonElement));
        result.Content.GetRawText().ShouldBe("""{"lang":"ar"}""");
    }

    [Fact]
    public void Drop_removes_the_value()
    {
        Run(Spec(new MigrationOp("drop", From: "body"), new MigrationOp("drop", From: "image/legacy")), """{"title":"T","body":"B","image":{"id":"1","legacy":true}}""", out var report)
            .ShouldBe("""{"title":"T","image":{"id":"1"}}""");
        report.Changes.Select(c => c.Path).ShouldBe(["/content/body", "/content/image/legacy"]);
    }

    [Fact]
    public void Split_cuts_a_text_and_the_last_part_keeps_the_rest()
    {
        var spec = Spec(new MigrationOp("split", From: "name", Into: [new("first"), new("last")], Separator: " "));
        Run(spec, """{"name":"Ada King Lovelace"}""", out var report).ShouldBe("""{"first":"Ada","last":"King Lovelace"}""");
        report.Changes.ShouldBe([
            new MigrationChange(0, "split", "/content/name"),
            new MigrationChange(0, "split", "/content/name", "/content/first"),
            new MigrationChange(0, "split", "/content/name", "/content/last")]);
        Run(spec, """{"name":"Ada"}""", out _).ShouldBe("""{"first":"Ada"}""");
    }

    [Fact]
    public void Split_may_keep_a_part_under_the_same_key()
    {
        Run(Spec(new MigrationOp("split", From: "name", Into: [new("name"), new("surname")], Separator: ",")), """{"name":"Ada, Lovelace"}""", out _)
            .ShouldBe("""{"name":"Ada","surname":"Lovelace"}""");
    }

    [Fact]
    public void Split_takes_a_list_by_position_and_warns_of_extra_items()
    {
        Run(Spec(new MigrationOp("split", From: "tags", Into: [new("main"), new("second")])), """{"tags":["a","b","c"]}""", out var report)
            .ShouldBe("""{"main":"a","second":"b"}""");
        var warning = report.Warnings.Single();
        warning.Code.ShouldBe(MigrationWarnings.SplitExtra);
        warning.Args!["count"].ShouldBe("3");
        warning.Args["targets"].ShouldBe("2");
    }

    [Fact]
    public void Split_takes_an_object_by_key()
    {
        Run(Spec(new MigrationOp("split", From: "place", Into: [new("city", "city"), new("country", "country")])), """{"place":{"city":"Cairo","country":"EG","x":1}}""", out _)
            .ShouldBe("""{"city":"Cairo","country":"EG"}""");
    }

    [Fact]
    public void Split_refuses_what_it_cannot_cut_or_a_taken_target()
    {
        var number = """{"n":5}""";
        Run(Spec(new MigrationOp("split", From: "n", Into: [new("a"), new("b")], Separator: ",")), number, out var report).ShouldBe(number);
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.NotSplittable);

        var taken = """{"name":"A B","last":"X"}""";
        Run(Spec(new MigrationOp("split", From: "name", Into: [new("first"), new("last")], Separator: " ")), taken, out report).ShouldBe(taken);
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.TargetTaken);
        report.Changed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("text", """{"v":12.50}""", """{"v":"12.50"}""")]
    [InlineData("text", """{"v":true}""", """{"v":"true"}""")]
    [InlineData("text", """{"v":[1,2]}""", """{"v":["1","2"]}""")]
    [InlineData("integer", """{"v":" 42 "}""", """{"v":42}""")]
    [InlineData("integer", """{"v":7.0}""", """{"v":7}""")]
    [InlineData("decimal", """{"v":"1.25"}""", """{"v":1.25}""")]
    [InlineData("boolean", """{"v":"TRUE"}""", """{"v":true}""")]
    [InlineData("boolean", """{"v":0}""", """{"v":false}""")]
    [InlineData("list", """{"v":"a"}""", """{"v":["a"]}""")]
    [InlineData("single", """{"v":["a"]}""", """{"v":"a"}""")]
    [InlineData("single", """{"v":[]}""", """{}""")]
    public void Convert_changes_the_kind(string kind, string content, string expected)
    {
        Run(Spec(new MigrationOp("convert", From: "v", Kind: kind)), content, out var report).ShouldBe(expected);
        report.Changes.Single().ShouldBe(new MigrationChange(0, "convert", "/content/v"));
        report.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("text", """{"v":"already"}""")]
    [InlineData("integer", """{"v":3}""")]
    [InlineData("list", """{"v":["a"]}""")]
    [InlineData("single", """{"v":"a"}""")]
    public void Convert_of_a_value_already_of_the_kind_is_no_change(string kind, string content)
    {
        Run(Spec(new MigrationOp("convert", From: "v", Kind: kind)), content, out var report).ShouldBe(content);
        report.ShouldBe(MigrationReport.None);
    }

    [Theory]
    [InlineData("integer", """{"v":"4.5"}""")]
    [InlineData("integer", """{"v":4.5}""")]
    [InlineData("decimal", """{"v":"1,5"}""")]
    [InlineData("boolean", """{"v":"yes"}""")]
    [InlineData("text", """{"v":{"a":1}}""")]
    [InlineData("integer", """{"v":["1","x"]}""")]
    public void Convert_leaves_what_it_cannot_convert_and_warns(string kind, string content)
    {
        Run(Spec(new MigrationOp("convert", From: "v", Kind: kind)), content, out var report).ShouldBe(content);
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.NotConvertible);
        report.Warnings.Single().Args!["kind"].ShouldBe(kind);
    }

    [Fact]
    public void Single_of_a_longer_list_keeps_the_first_and_warns()
    {
        Run(Spec(new MigrationOp("convert", From: "v", Kind: "single")), """{"v":["a","b"]}""", out var report).ShouldBe("""{"v":"a"}""");
        report.Warnings.Single().Code.ShouldBe(MigrationWarnings.ListCut);
    }

    [Fact]
    public void Style_ops_change_the_style_only()
    {
        var result = FieldMigration.Apply(Spec(new MigrationOp("rename", From: "width", To: "size", Scope: "style")), Json("""{"width":"x"}"""), Json("""{"width":"wide"}"""));
        result.Content.GetRawText().ShouldBe("""{"width":"x"}""");
        result.Style.GetRawText().ShouldBe("""{"size":"wide"}""");
        result.Report.Changes.Single().ShouldBe(new MigrationChange(0, "rename", "/style/width", "/style/size"));
    }

    [Fact]
    public void Ops_run_in_order_on_each_others_result()
    {
        Run(Spec(
                new MigrationOp("rename", From: "title", To: "headline"),
                new MigrationOp("setDefault", To: "headline", Value: Json("\"Untitled\"")),
                new MigrationOp("move", From: "headline", To: "seo/title")),
            """{"x":1}""", out var report).ShouldBe("""{"x":1,"seo":{"title":"Untitled"}}""");
        report.Changes.Select(c => c.Op).ShouldBe([1, 2]);
    }

    [Fact]
    public void The_text_overload_returns_the_input_when_nothing_changes()
    {
        const string spaced = "{ \"a\" : 1 }";
        FieldMigration.Apply(Spec(new MigrationOp("drop", From: "b")), spaced).Values.ShouldBe(spaced);
        FieldMigration.Apply(Spec(new MigrationOp("drop", From: "a")), spaced).Values.ShouldBe("{}");
    }

    [Fact]
    public void Apply_is_deterministic()
    {
        var spec = Spec(
            new MigrationOp("rename", From: "title", To: "headline"),
            new MigrationOp("split", From: "name", Into: [new("first"), new("last")], Separator: " "),
            new MigrationOp("convert", From: "count", Kind: "integer"),
            new MigrationOp("convert", From: "tags", Kind: "single"),
            new MigrationOp("move", From: "summary", To: "seo/description"),
            new MigrationOp("setDefault", To: "lang", Value: Json("\"ar\"")),
            new MigrationOp("drop", From: "legacy"));
        const string content = """{"legacy":1,"title":"T","name":"A B C","count":"3","tags":["x","y"],"summary":"S","u":"üل"}""";
        var first = FieldMigration.Apply(spec, Json(content));
        var firstText = first.Content.GetRawText();
        var firstReport = JsonSerializer.Serialize(first.Report);
        for (var i = 0; i < 20; i++)
        {
            var again = FieldMigration.Apply(spec, Json(content));
            again.Content.GetRawText().ShouldBe(firstText);
            JsonSerializer.Serialize(again.Report).ShouldBe(firstReport);
        }
        // The same values read back (another parse of the same JSON) migrate to the same bytes.
        FieldMigration.Apply(spec, Json(JsonSerializer.Serialize(Json(content)))).Content.GetRawText().ShouldBe(firstText);
        // A changed object is written by System.Text.Json's default encoder: non-ASCII text as \u escapes, the same value.
        firstText.ShouldBe("{\"headline\":\"T\",\"count\":3,\"tags\":\"x\",\"u\":\"\\u00FC\\u0644\",\"first\":\"A\",\"last\":\"B C\",\"seo\":{\"description\":\"S\"},\"lang\":\"ar\"}");
        // Applying the spec to its own result changes nothing more but the warnings it gives.
        FieldMigration.Apply(spec, first.Content).Report.Changes.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyNode_wraps_children_and_moves_the_version()
    {
        var node = new ContentNode("post.news", 2, Json("""{"headline":"H"}"""), Json("{}"), [
            new("block.lead", 1, Json("{}"), Json("{}"), null, "lead"),
            new("block.paragraph", 1, Json("""{"text":"a"}"""), Json("{}"), null, "p1"),
            new("block.image", 1, Json("{}"), Json("{}"), null, "i1")
        ], "root");
        var spec = WellKnownMigrations.Body(2, ["block.paragraph", "block.image"], 4);
        var taken = new HashSet<string> { "root", "lead", "p1", "i1", "body" };

        var result = FieldMigration.ApplyNode(spec, 3, node, taken);
        result.Node.FieldVersion.ShouldBe(3);
        result.Node.Children!.Select(c => c.Field).ShouldBe(["block.lead", "block.body"]);
        var body = result.Node.Children![1];
        body.NodeId.ShouldBe("body-2");
        body.FieldVersion.ShouldBe(4);
        body.Children!.Select(c => c.NodeId).ShouldBe(["p1", "i1"]);
        result.Report.Changes.ShouldBe([
            new MigrationChange(0, "wrap", "/children/1", "/children/1/children/0"),
            new MigrationChange(0, "wrap", "/children/2", "/children/1/children/1")]);
        taken.ShouldContain("body-2");

        // A node that holds the body already is left as it is.
        FieldMigration.ApplyNode(spec, 3, result.Node with { FieldVersion = 2 }).Report.ShouldBe(MigrationReport.None);
    }

    [Fact]
    public void Wrap_with_no_fields_listed_still_makes_the_wrapper()
    {
        var node = new ContentNode("post.news", 1, Json("{}"), Json("{}"), [new("block.lead", 1, Json("{}"), Json("{}"))]);
        var result = FieldMigration.ApplyNode(WellKnownMigrations.Body(1, [], 1), 2, node);
        result.Node.Children!.Select(c => c.Field).ShouldBe(["block.body", "block.lead"]);
        result.Node.Children![0].Children.ShouldBeEmpty();
    }

    [Fact]
    public void ApplyTree_chains_steps_and_leaves_other_fields()
    {
        var tree = new ContentNode("post.news", 1, Json("""{"title":"T"}"""), Json("{}"), [
            new("block.quote", 1, Json("""{"by":"X"}"""), Json("{}"), [new("block.quote", 1, Json("""{"by":"Y"}"""), Json("{}"))]),
            new("block.paragraph", 1, Json("""{"by":"Z"}"""), Json("{}"))
        ]);
        FieldMigrationStep[] steps = [
            new(2, new FieldMigrationSpec(1, [new MigrationOp("rename", From: "by", To: "author")])),
            new(3, new FieldMigrationSpec(2, [new MigrationOp("setDefault", To: "cite", Value: Json("\"-\""))]))
        ];

        var result = FieldMigration.ApplyTree(tree, "block.quote", steps);
        result.Nodes.ShouldBe(2);
        result.Root.Children![0].FieldVersion.ShouldBe(3);
        result.Root.Children![0].Content.GetRawText().ShouldBe("""{"author":"X","cite":"-"}""");
        result.Root.Children![0].Children![0].Content.GetRawText().ShouldBe("""{"author":"Y","cite":"-"}""");
        result.Root.Children![1].ShouldBeSameAs(tree.Children![1]);
        result.Report.Changes.Select(c => c.Path).ShouldBe([
            "/children/0/content/by", "/children/0/content/cite", "/children/0/children/0/content/by", "/children/0/children/0/content/cite"]);

        var none = FieldMigration.ApplyTree(tree, "block.image", steps);
        none.Nodes.ShouldBe(0);
        none.Root.ShouldBeSameAs(tree);
    }

    [Fact]
    public void A_version_bump_without_value_changes_still_counts_the_node()
    {
        var tree = new ContentNode("block.text", 4, Json("""{"text":"x"}"""), Json("{}"));
        var result = FieldMigration.ApplyTree(tree, "block.text", [new(5, WellKnownMigrations.AsIs(4))]);
        result.Nodes.ShouldBe(1);
        result.Report.Changed.ShouldBeFalse();
        result.Root.FieldVersion.ShouldBe(5);
    }

    [Fact]
    public void The_legacy_root_fill_is_a_spec()
    {
        Run(WellKnownMigrations.LegacyRoot(), """{"title":"T","body":"B"}""", out _).ShouldBe("""{"headline":"T"}""");
        Run(WellKnownMigrations.LegacyRoot(hasHeadline: false), """{"title":"T","body":"B"}""", out _).ShouldBe("{}");
        FieldMigration.MigratedKey(WellKnownMigrations.LegacyRoot(), "title").ShouldBe("headline");
        FieldMigration.MigratedKey(WellKnownMigrations.LegacyRoot(), "body").ShouldBeNull();
    }

    [Fact]
    public void MigratedKey_follows_renames_and_moves()
    {
        var spec = Spec(new MigrationOp("rename", From: "a", To: "b"), new MigrationOp("move", From: "b", To: "c"), new MigrationOp("move", From: "d", To: "e/f"), new MigrationOp("split", From: "g", Into: [new("h")]));
        FieldMigration.MigratedKey(spec, "a").ShouldBe("c");
        FieldMigration.MigratedKey(spec, "d").ShouldBeNull();
        FieldMigration.MigratedKey(spec, "g").ShouldBeNull();
        FieldMigration.MigratedKey(spec, "z").ShouldBe("z");
    }

    [Fact]
    public void The_spec_round_trips_as_web_JSON()
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var spec = Spec(new MigrationOp("split", From: "name", Into: [new("first"), new("last", "x")], Separator: " "), new MigrationOp("setDefault", To: "n", Value: Json("1")));
        var json = JsonSerializer.Serialize(spec, web);
        json.ShouldContain("\"fromVersion\":1");
        json.ShouldContain("\"op\":\"split\"");
        var back = JsonSerializer.Deserialize<FieldMigrationSpec>(json, web)!;
        JsonSerializer.Serialize(back, web).ShouldBe(json);
    }
}
