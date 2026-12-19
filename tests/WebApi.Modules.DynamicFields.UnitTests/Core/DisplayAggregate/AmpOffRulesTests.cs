using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate;

/// <summary>
/// With the tenant's AMP off (Module.Seo's setting, sent by the editor as <c>amp: false</c>), the AMP tree blocks neither
/// saving nor publishing: its problems are warnings. The tree itself is kept as it is. On (the default), nothing changes.
/// </summary>
public class AmpOffRulesTests
{
    /// <summary>An image card whose AMP tree names a value the field doesn't have.</summary>
    private static DisplayDraft BrokenAmp(string defaultProperty = "asset") => WithTree(
        $$"""{ "kind": "value", "id": "image", "property": "{{defaultProperty}}", "as": "image" }""") with
    {
        Trees = new DisplayTrees(
            NodeOf($$"""{ "kind": "value", "id": "image", "property": "{{defaultProperty}}", "as": "image" }"""),
            Amp: NodeOf("""{ "kind": "stack", "id": "amp", "children": [ { "kind": "value", "id": "gone", "property": "nope", "as": "text" } ] }"""))
    };

    [Fact]
    public void With_amp_on_the_amp_tree_must_be_right()
    {
        var check = DisplayRules.Check("block.image", "card", BrokenAmp(), [ImageV1]);

        check.Errors.Select(e => e.Path).ShouldBe(["/trees/amp/children/0/property"]);
    }

    [Fact]
    public void With_amp_off_the_amp_trees_problems_are_warnings_and_the_tree_is_kept()
    {
        var check = DisplayRules.Check("block.image", "card", BrokenAmp(), [ImageV1], amp: false);

        check.HasErrors.ShouldBeFalse();
        var warning = check.Warnings.ShouldHaveSingleItem();
        warning.Path.ShouldBe("/trees/amp/children/0/property");
        warning.Message.ShouldEndWith(DisplayRules.AmpOffNote);

        var amp = check.Draft.Trees.Amp.ShouldNotBeNull();
        amp.Id.ShouldBe("amp");
        amp.Nodes!.ShouldHaveSingleItem().Property.ShouldBe("nope");
    }

    [Fact]
    public void With_amp_off_the_other_trees_still_must_be_right()
    {
        var check = DisplayRules.Check("block.image", "card", BrokenAmp(defaultProperty: "photographer"), [ImageV1], amp: false);

        check.Errors.Select(e => e.Path).ShouldBe(["/trees/default/property"]);
    }

    [Fact]
    public void With_amp_off_a_page_display_publishes_without_the_roles_in_its_amp_tree()
    {
        var draft = WithTree("""{ "kind": "divider" }""") with
        {
            Trees = new DisplayTrees(
                NodeOf("""{ "kind": "stack", "children": [ { "kind": "value", "property": "headline", "as": "heading" } ] }"""),
                Amp: NodeOf("""{ "kind": "value", "property": "summary", "as": "text" }"""))
        };

        DisplayRules.Check("post.news", "full", draft, [NewsV1], publishing: true).Errors.Select(e => e.Path).ShouldBe(["/trees/amp"]);

        var off = DisplayRules.Check("post.news", "full", draft, [NewsV1], publishing: true, amp: false);
        off.HasErrors.ShouldBeFalse();
        off.Warnings.ShouldContain(w => w.Path == "/trees/amp" && w.Message.Contains("title"));
    }

    [Theory]
    [InlineData("/trees/amp", true)]
    [InlineData("/trees/amp/children/0", true)]
    [InlineData("/trees/ampx", false)]
    [InlineData("/trees/mobile", false)]
    [InlineData("/title", false)]
    public void An_issue_is_about_the_amp_tree_by_its_path(string path, bool amp) => DisplayRules.IsAmpPath(path).ShouldBe(amp);
}
