using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Head;
using soft.square.net.DynamicFields.Rendering.JsonLd;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// A field's value rules where content is shown: a value its condition hides is not rendered or published, and a
/// calculated value is computed. The field travels through the API's JSON, as hosts read it.
/// </summary>
public sealed class ValueRulesTests
{
    private const string Kind = "post.match";

    private static Core.ValueCondition When(string key, Core.TestOperator op, params string[] to) => new([new Core.ValueTest(key, op, to)]);

    private static RenderField Match()
    {
        var draft = new Core.FieldDraft("Match", "NewsArticle", true,
        [
            new Core.FieldProperty("headline", "Headline", Core.PropertyKind.Text, Required: true, SchemaProperty: "headline"),
            new Core.FieldProperty("finished", "Finished", Core.PropertyKind.Boolean),
            new Core.FieldProperty("home", "Home goals", Core.PropertyKind.Integer),
            new Core.FieldProperty("away", "Away goals", Core.PropertyKind.Integer),
            new Core.FieldProperty("result", "Result", Core.PropertyKind.Text, SchemaProperty: "description",
                Rules: new(Formula: "if(home > away, \"Home win\", if(home < away, \"Away win\", \"Draw\"))", VisibleWhen: When("finished", Core.TestOperator.Is, "true"))),
            new Core.FieldProperty("goals", "Goals", Core.PropertyKind.Integer, Rules: new(Formula: "home + away"))
        ], [], []) { UrlPrefix = "matches" };
        return JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(TestData.Snapshot(Kind, draft), Core.FieldJson.Options), RenderJson.Options)!;
    }

    private static RenderCatalog Catalog() => new RenderCatalog().Add(Match());

    private static RenderContent Post(bool finished) =>
        TestData.C(Kind, new { headline = "Cup final", finished, home = 3, away = 1, result = "Stored by hand", goals = 99 });

    [Fact]
    public void The_field_json_carries_the_rules()
    {
        var field = Match();
        var result = field.Property("result")!.Rules.ShouldNotBeNull();
        result.VisibleWhen.ShouldNotBeNull().Tests.ShouldHaveSingleItem().Op.ShouldBe(TestOperator.Is);
        field.Property("goals")!.Rules!.Formula.ShouldBe("home + away");
        field.Property("headline")!.Rules.ShouldBeNull();
    }

    [Fact]
    public void Calculated_values_are_computed_whatever_was_stored()
    {
        var applied = RenderLogic.Apply(Post(finished: true), Catalog());
        applied.Content.GetProperty("goals").GetInt32().ShouldBe(4);
        applied.Content.GetProperty("result").GetString().ShouldBe("Home win");
    }

    [Fact]
    public void A_hidden_value_is_not_there()
    {
        var applied = RenderLogic.Apply(Post(finished: false), Catalog());
        applied.Content.TryGetProperty("result", out _).ShouldBeFalse();
        applied.Content.GetProperty("headline").GetString().ShouldBe("Cup final");
    }

    [Fact]
    public void Applying_the_rules_twice_is_applying_them_once()
    {
        var once = RenderLogic.Apply(Post(finished: true), Catalog());
        RenderLogic.Apply(once, Catalog()).ShouldBeSameAs(once);
    }

    [Fact]
    public void A_content_without_rules_is_the_same_instance()
    {
        var content = TestData.C("block.paragraph", new { text = "<p>Text</p>" });
        RenderLogic.Apply(content, TestData.Catalog()).ShouldBeSameAs(content);
    }

    [Fact]
    public void A_childs_rules_are_applied_by_its_own_field()
    {
        var root = TestData.C("block.unknown", new { }, null, null, Post(finished: false));
        var child = RenderLogic.Apply(root, Catalog()).Children!.ShouldHaveSingleItem();
        child.Content.TryGetProperty("result", out _).ShouldBeFalse();
        child.Content.GetProperty("goals").GetInt32().ShouldBe(4);
    }

    [Fact]
    public void The_page_shows_what_the_rules_leave()
    {
        var catalog = Catalog();
        var shown = Render.Run(new(Post(finished: true), catalog, "full", Device.Default, "en", RenderMode.Page, TestData.Sources("en"), TestData.Page("cup-final", "en")));
        shown.Html.ShouldContain("Home win");
        shown.Html.ShouldNotContain("Stored by hand");
        shown.Html.ShouldNotContain("99");

        var hidden = Render.Run(new(Post(finished: false), catalog, "full", Device.Default, "en", RenderMode.Page, TestData.Sources("en"), TestData.Page("cup-final", "en")));
        hidden.Html.ShouldNotContain("Home win");
        hidden.Html.ShouldNotContain("Stored by hand");
    }

    [Fact]
    public void The_head_and_the_json_ld_read_what_the_rules_leave()
    {
        var catalog = Catalog();
        PageJsonLd.Build(Post(finished: true), catalog)!["description"]!.GetValue<string>().ShouldBe("Home win");
        PageJsonLd.Build(Post(finished: false), catalog)!["description"].ShouldBeNull();

        SeoHead.Resolve(Post(finished: true), catalog, null, "en", null)!.Description.Value.ShouldBe("Home win");
        SeoHead.Resolve(Post(finished: false), catalog, null, "en", null)!.Description.Value.ShouldBeNull();
    }
}
