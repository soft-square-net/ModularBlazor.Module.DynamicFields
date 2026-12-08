using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>
/// The starter <c>block.factbox</c> and <c>block.correction</c> (proposal #20): their definitions pass the field rules,
/// every body and section holds them, their values validate with the existing codes (no new ones), and the JSON-LD
/// builder puts corrections and clarifications on the post as <c>correction</c> (CorrectionComment) and leaves the
/// factbox and updates out.
/// </summary>
public class FactboxCorrectionFieldTests
{
    private static FieldSnapshot Starter(string key) =>
        Publish(key, StarterFields.Find(key)!.Draft, new Dictionary<string, int>());

    private static IReadOnlyList<ContentIssue> Issues(string key, string content) =>
        ContentTreeValidator.ValidateValues(Starter(key), JsonDocument.Parse(content).RootElement, JsonDocument.Parse("{}").RootElement);

    [Fact]
    public void TheFactboxIsASidebarWithATitleFactsAndASource()
    {
        var draft = FieldRules.Check(StarterFields.Factbox, StarterFields.Find(StarterFields.Factbox).ShouldNotBeNull().Draft);
        draft.SchemaType.ShouldBe("WPSideBar");
        draft.CanBeRoot.ShouldBeFalse();
        draft.Properties.Select(p => (p.Key, p.Kind, p.Required, p.Multiple)).ShouldBe(
        [
            ("title", PropertyKind.Text, true, false),
            ("items", PropertyKind.Text, true, true),
            ("source", PropertyKind.Text, false, false)
        ]);
        draft.Properties.Single(p => p.Key == "title").SchemaProperty.ShouldBe("name");
        draft.Properties.Where(p => p.Key != "title").ShouldAllBe(p => p.SchemaProperty == null);
        draft.Style.Select(s => s.Key).ShouldBe(["tone", "background", "width"]);
        draft.Style.Single(s => s.Key == "background").Type.ShouldBe(StyleType.Color);
    }

    [Fact]
    public void TheCorrectionHasAPickedKindItsTextAndItsDate()
    {
        var draft = FieldRules.Check(StarterFields.Correction, StarterFields.Find(StarterFields.Correction).ShouldNotBeNull().Draft);
        draft.SchemaType.ShouldBe("CorrectionComment");
        var kind = draft.Properties.Single(p => p.Key == "kind");
        kind.Kind.ShouldBe(PropertyKind.Choice);
        kind.Required.ShouldBeTrue();
        kind.Options.ShouldBe(["correction", "update", "clarification"]);
        draft.Properties.Single(p => p.Key == "text").ShouldSatisfyAllConditions(
            p => p.Required.ShouldBeTrue(), p => p.SchemaProperty.ShouldBe("text"), p => p.MaxLength.ShouldBe(1000));
        draft.Properties.Single(p => p.Key == "date").ShouldSatisfyAllConditions(
            p => p.Kind.ShouldBe(PropertyKind.Date), p => p.Required.ShouldBeTrue(), p => p.SchemaProperty.ShouldBe("datePublished"));
    }

    [Fact]
    public void BothAreInEveryBodyAndSectionAndInstalledBeforeThem()
    {
        StarterFields.BodyContentKeys.ShouldContain(StarterFields.Factbox);
        StarterFields.BodyContentKeys.ShouldContain(StarterFields.Correction);
        foreach (var container in (string[])[StarterFields.Body, StarterFields.Section])
        {
            var children = StarterFields.Find(container)!.Draft.Children.Select(c => c.FieldKey).ToList();
            children.ShouldContain(StarterFields.Factbox);
            children.ShouldContain(StarterFields.Correction);
        }
        var order = StarterFields.WithChildren([StarterFields.Body]).ToList();
        order.IndexOf(StarterFields.Factbox).ShouldBeLessThan(order.IndexOf(StarterFields.Section));
        order.IndexOf(StarterFields.Correction).ShouldBeLessThan(order.IndexOf(StarterFields.Section));
    }

    [Fact]
    public void BothSchemaTypesAreInTheCatalog()
    {
        SchemaOrg.CreativeWorkTypes.ShouldContain("WPSideBar");
        SchemaOrg.CreativeWorkTypes.ShouldContain("CorrectionComment");
        SchemaOrgCatalog.PathOf("CorrectionComment").ShouldContain("Comment");
        SchemaOrgCatalog.PathOf("WPSideBar").ShouldContain("WebPageElement");
    }

    [Fact]
    public void ValuesValidateWithTheExistingCodes()
    {
        Issues(StarterFields.Factbox, """{ "title": "Key facts", "items": ["Founded: 1952"] }""").ShouldBeEmpty();
        Issues(StarterFields.Factbox, """{ "title": "Key facts", "items": [] }""").Select(i => i.Path).ShouldBe(["/content/items"]);
        Issues(StarterFields.Correction, """{ "kind": "update", "text": "A new figure was added.", "date": "2026-12-08" }""").ShouldBeEmpty();

        var wrong = Issues(StarterFields.Correction, """{ "kind": "retraction", "text": "x", "date": "yesterday" }""");
        wrong.Select(i => i.Path).ShouldBe(["/content/kind", "/content/date"], ignoreOrder: true);
        Issues(StarterFields.Correction, "{}").Select(i => i.Path).ShouldBe(["/content/kind", "/content/text", "/content/date"], ignoreOrder: true);
        // No new issue codes: every one is already documented.
        wrong.ShouldAllBe(i => IssueCodes.All.Any(c => c.Code == i.Code));
    }

    [Fact]
    public void TheListViewIsOfferedForTextInDisplays() =>
        DisplayNodeKinds.AsFor[PropertyKind.Text].ShouldBe(["text", "heading", "badge", "list"]);

    // ---- JSON-LD ----------------------------------------------------------------------------------------------------

    private static readonly Func<string, int, FieldSnapshot?> Resolve = (key, version) =>
        version == 1 && StarterFields.Find(key) is { } starter
            ? Publish(key, starter.Draft, starter.Draft.Children.ToDictionary(c => c.FieldKey, _ => 1))
            : null;

    private static ContentNode Story(params string[] kinds) =>
        Node("post.news",
            """{ "headline": "Budget day", "author": ["Sam Writer"], "datePublished": "2026-12-01T09:00:00+02:00" }""", "{}",
            [
                Node("block.paragraph", """{ "text": "<p>The budget was read today.</p>" }"""),
                Node(StarterFields.Factbox, """{ "title": "Key facts", "items": ["Deficit: 3.1%"], "source": "Ministry" }"""),
                .. kinds.Select((kind, i) => Node(StarterFields.Correction,
                    $$"""{ "kind": "{{kind}}", "text": "Note {{i}}.", "date": "2026-12-0{{i + 2}}" }"""))
            ]);

    [Fact]
    public void CorrectionsAndClarificationsAreThePostsCorrection()
    {
        var ld = JsonLdBuilder.Build(Story("correction", "update", "clarification"), Resolve).JsonLd;
        ld["correction"]!.ToJsonString().ShouldBe(
            """[{"@type":"CorrectionComment","text":"Note 0.","datePublished":"2026-12-02"},{"@type":"CorrectionComment","text":"Note 2.","datePublished":"2026-12-04"}]""");
        ld["articleBody"]!.GetValue<string>().ShouldBe("The budget was read today.");
        ld.ToJsonString().ShouldNotContain("Key facts");
        ld.ToJsonString().ShouldNotContain("Deficit");
        ld.ToJsonString().ShouldNotContain("Note 1.");
    }

    [Fact]
    public void OnlyAnUpdateAddsNoCorrection() =>
        JsonLdBuilder.Build(Story("update"), Resolve).JsonLd.ContainsKey("correction").ShouldBeFalse();
}
