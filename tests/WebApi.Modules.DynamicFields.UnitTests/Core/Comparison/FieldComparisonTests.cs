using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.Comparison;

public class FieldComparisonTests
{
    private static FieldSnapshot V1 => NewsV1();

    private static FieldSnapshot NewsV1()
    {
        var field = FieldDefinition.Create("post.news", NewsPost(), "author-1", Now);
        return field.Publish(new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 }, "author-1", Now).Snapshot;
    }

    private static FieldProperty Prop(FieldSnapshot s, string key) => s.Properties.Single(p => p.Key == key);

    private static FieldSnapshot WithProp(FieldSnapshot s, string key, Func<FieldProperty, FieldProperty> change) =>
        s with { Version = s.Version + 1, Properties = [.. s.Properties.Select(p => p.Key == key ? change(p) : p)] };

    [Fact]
    public void TheSameVersionHasNoChanges()
    {
        FieldComparison.Compare(V1, V1).ShouldBeEmpty();
    }

    [Fact]
    public void AVersionNumberAloneIsNoChange()
    {
        FieldComparison.Compare(V1, V1 with { Version = 7 }).ShouldBeEmpty();
    }

    [Fact]
    public void ValuesAddedAndRemovedAreNamedByKeyAndLabel()
    {
        var v2 = V1 with
        {
            Properties = [.. V1.Properties.Where(p => p.Key != "summary"), new FieldProperty("byline", "Byline", PropertyKind.Text)]
        };

        var changes = FieldComparison.Compare(V1, v2);

        changes.ShouldContain(new RevisionChange(ChangeArea.Value, ChangeOp.Removed, "/properties/summary", "summary", null, "\"Summary\"", null));
        changes.ShouldContain(new RevisionChange(ChangeArea.Value, ChangeOp.Added, "/properties/byline", "byline", null, null, "\"Byline\""));
        changes.Count.ShouldBe(2);
    }

    [Fact]
    public void EachAspectOfAValueGoesToItsArea()
    {
        var v2 = WithProp(V1, "headline", p => p with
        {
            Label = "Title",
            Kind = PropertyKind.RichText,
            Widget = "textarea",
            MaxLength = 120,
            Required = false,
            Index = new ValueIndex(IndexAs.Text)
        });

        var changes = FieldComparison.Compare(V1, v2);

        changes.Select(c => (c.Area, c.Aspect)).ShouldBe(
            [
                (ChangeArea.Value, "label"), (ChangeArea.Kind, "kind"), (ChangeArea.Validation, "required"),
                (ChangeArea.Validation, "maxLength"), (ChangeArea.Index, "index"), (ChangeArea.Widget, "widget")
            ], ignoreOrder: true);
        changes.ShouldAllBe(c => c.Op == ChangeOp.Changed && c.Subject == "headline");
        changes.Single(c => c.Aspect == "maxLength").ShouldSatisfyAllConditions(
            c => c.Path.ShouldBe("/properties/headline/maxLength"),
            c => c.From.ShouldBe("110"),
            c => c.To.ShouldBe("120"));
        changes.Single(c => c.Aspect == "index").To.ShouldBe("""{"as":"Text","facet":false,"sort":false}""");
    }

    [Fact]
    public void OptionsAndPickerAreValidationAndWidget()
    {
        var v2 = WithProp(V1, "section", p => p with { Options = ["news", "sports"], Picker = "radios" });

        var changes = FieldComparison.Compare(V1, v2);

        changes.Single(c => c.Aspect == "options").Area.ShouldBe(ChangeArea.Validation);
        changes.Single(c => c.Aspect == "picker").Area.ShouldBe(ChangeArea.Widget);
    }

    [Fact]
    public void OneValueMovedIsOneMove()
    {
        // headline, summary, topics, section → section, headline, summary, topics: only section moved.
        var v2 = V1 with { Properties = [Prop(V1, "section"), Prop(V1, "headline"), Prop(V1, "summary"), Prop(V1, "topics")] };

        var changes = FieldComparison.Compare(V1, v2);

        changes.ShouldHaveSingleItem().ShouldBe(new RevisionChange(ChangeArea.Order, ChangeOp.Moved, "/properties/section", "section", "position", "4", "1"));
    }

    [Fact]
    public void BasicsStyleAndChildrenAreCompared()
    {
        var v2 = V1 with
        {
            Title = "News story",
            Style = [new StyleProperty("layout", "Layout", ["standard", "wide", "full"], Default: "wide")],
            Children = [V1.Children[0] with { Version = 2 }, V1.Children[1] with { Max = 20 }]
        };

        var changes = FieldComparison.Compare(V1, v2);

        changes.ShouldContain(new RevisionChange(ChangeArea.Basics, ChangeOp.Changed, "/title", null, "title", "\"News post\"", "\"News story\""));
        changes.Where(c => c.Area == ChangeArea.Style).Select(c => c.Aspect).ShouldBe(["values", "default"], ignoreOrder: true);
        changes.Where(c => c.Area == ChangeArea.Child).Select(c => (c.Subject, c.Aspect)).ShouldBe(
            [("block.paragraph", "version"), ("block.image", "max")], ignoreOrder: true);
    }

    [Fact]
    public void FormModesAreComparedValueByValue()
    {
        var quick = new FormMode("quick", "Quick", [new FormModeValue("headline"), new FormModeValue("summary", "textarea")]);
        var a = V1 with { FormModes = [quick], DefaultFormMode = "quick" };
        var b = V1 with
        {
            FormModes =
            [
                quick with { Label = "Fast", Values = [new FormModeValue("headline", "textarea"), new FormModeValue("topics")], Style = false },
                new FormMode("seo", "SEO", [new FormModeValue("summary")])
            ]
        };

        var changes = FieldComparison.Compare(a, b);

        changes.ShouldAllBe(c => c.Area == ChangeArea.FormMode);
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Added, "/formModes/seo", "seo", null, null, "\"SEO\""));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Changed, "/formModes/quick/label", "quick", "label", "\"Quick\"", "\"Fast\""));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Changed, "/formModes/quick/style", "quick", "style", "true", "false"));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Removed, "/formModes/quick/values/summary", "quick", "value", "\"summary\"", null));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Added, "/formModes/quick/values/topics", "quick", "value", null, "\"topics\""));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Changed, "/formModes/quick/values/headline/widget", "quick", "widget", null, "\"textarea\""));
        changes.ShouldContain(new RevisionChange(ChangeArea.FormMode, ChangeOp.Changed, "/defaultFormMode", null, "defaultFormMode", "\"quick\"", "\"full\""));
    }

    [Fact]
    public void LeftOutAndDefaultReadTheSame()
    {
        // Required false written or left out, and no groups against an empty list, are no change.
        var v2 = V1 with { Groups = [], FormModes = [] };

        FieldComparison.Compare(V1, v2).ShouldBeEmpty();
    }

    [Fact]
    public void TheDraftComparesAsTheVersionItWouldPublish()
    {
        var field = FieldDefinition.Create("post.news", NewsPost(), "author-1", Now);
        field.Publish(new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 }, "author-1", Now);
        field.EditDraft(NewsPost() with { Title = "News story" }, Now);

        var draft = FieldComparison.DraftSnapshot(field, new Dictionary<string, int> { ["block.paragraph"] = 3 });

        draft.Version.ShouldBe(2);
        draft.Dialect.ShouldBe(FieldDialect.Uri);
        draft.Children.Select(c => (c.FieldKey, c.Version)).ShouldBe([("block.paragraph", 3), ("block.image", 0)]);
        FieldComparison.Compare(field.GetVersion(1)!.Snapshot, draft).Select(c => c.Aspect)
            .ShouldBe(["title", "version", "version"], ignoreOrder: true);
    }
}
