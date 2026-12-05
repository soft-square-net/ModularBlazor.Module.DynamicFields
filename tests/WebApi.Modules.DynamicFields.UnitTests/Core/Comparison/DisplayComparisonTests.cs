using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.Comparison;

public class DisplayComparisonTests
{
    private static DisplaySide Card => DisplaySide.Of(ImageCard());

    private static DisplaySide Tree(string json) => DisplaySide.Of(WithTree(json));

    [Fact]
    public void TheSameRevisionHasNoChanges()
    {
        DisplayComparison.Compare(Card, Card).ShouldBeEmpty();
    }

    [Fact]
    public void TitleFitsAndViewsAreCompared()
    {
        var b = DisplaySide.Of(ImageCard("^2")) with
        {
            Title = new Dictionary<string, string> { ["en"] = "Big card", ["ar"] = "بطاقة" },
            Trees = Card.Trees with { Amp = null, Mobile = NodeOf("""{ "kind": "value", "id": "image", "property": "asset", "as": "image" }""") }
        };

        var changes = DisplayComparison.Compare(Card, b);

        changes.Select(c => (c.Area, c.Op, c.Path)).ShouldBe(
            [
                (ChangeArea.Basics, ChangeOp.Changed, "/title"),
                (ChangeArea.Basics, ChangeOp.Changed, "/fits"),
                (ChangeArea.View, ChangeOp.Added, "/trees/mobile"),
                (ChangeArea.View, ChangeOp.Removed, "/trees/amp")
            ]);
        changes[1].To.ShouldBe("\"^2\"");
    }

    [Fact]
    public void NodesAreMatchedByIdAndComparedByAspect()
    {
        var a = Tree("""
            { "kind": "stack", "id": "root", "children": [
              { "kind": "value", "id": "img", "property": "asset", "as": "image" },
              { "kind": "value", "id": "cap", "property": "caption", "as": "text" },
              { "kind": "divider", "id": "line" } ] }
            """);
        var b = Tree("""
            { "kind": "stack", "id": "root", "tokens": { "spacing": "lg" }, "children": [
              { "kind": "value", "id": "cap", "property": "caption", "as": "badge", "if": { "has-value": "caption" } },
              { "kind": "value", "id": "img", "property": "asset", "as": "image" },
              { "kind": "value", "id": "cred", "property": "credit", "as": "text" } ] }
            """);

        var changes = DisplayComparison.Compare(a, b);

        changes.ShouldAllBe(c => c.Area == ChangeArea.Node);
        changes.Select(c => (c.Op, c.Subject, c.Aspect)).ShouldBe(
            [
                (ChangeOp.Removed, "line", null),
                (ChangeOp.Changed, "root", "tokens"),
                (ChangeOp.Changed, "cap", "as"),
                (ChangeOp.Changed, "cap", "if"),
                (ChangeOp.Moved, "img", "position"),
                (ChangeOp.Added, "cred", null)
            ], ignoreOrder: true);
        changes.Single(c => c.Op == ChangeOp.Added).ShouldSatisfyAllConditions(
            c => c.Path.ShouldBe("/trees/default/cred"),
            c => c.To.ShouldBe("\"value credit\""));
    }

    [Fact]
    public void ANodeUnderAnotherParentMoved()
    {
        var a = Tree("""{ "kind": "stack", "id": "root", "children": [ { "kind": "row", "id": "r" }, { "kind": "divider", "id": "d" } ] }""");
        var b = Tree("""{ "kind": "stack", "id": "root", "children": [ { "kind": "row", "id": "r", "children": [ { "kind": "divider", "id": "d" } ] } ] }""");

        DisplayComparison.Compare(a, b).ShouldHaveSingleItem()
            .ShouldBe(new RevisionChange(ChangeArea.Node, ChangeOp.Moved, "/trees/default/d", "d", "parent", "\"root\"", "\"r\""));
    }
}
