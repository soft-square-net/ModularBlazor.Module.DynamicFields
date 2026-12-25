using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate;

public class DisplayRulesTests
{
    private static DisplayCheck CheckImage(DisplayDraft draft, params FieldSnapshot[] versions) =>
        DisplayRules.Check("block.image", "card", draft, versions.Length == 0 ? [ImageV1] : versions);

    private static string Errors(DisplayCheck check) => string.Join("\n", check.Errors);

    [Fact]
    public void TheDesignsImageCardFitsAndEveryNodeGetsAnId()
    {
        var check = CheckImage(ImageCard());

        check.HasErrors.ShouldBeFalse(Errors(check));
        check.Fits.ShouldBe(new DisplayFits(1, null));
        check.Draft.Fits.ShouldBe("^1");
        var nodes = check.Draft.Trees.Default.Nodes!;
        nodes.ShouldAllBe(n => !string.IsNullOrEmpty(n.Id));
        nodes[0].Id.ShouldBe("image");
        nodes.Select(n => n.Id).ShouldBeUnique();
        check.Draft.Trees.Amp!.Id.ShouldBe("image"); // the same node in another device's tree
    }

    [Fact]
    public void GivenIdsSurviveASecondCheck()
    {
        var first = CheckImage(ImageCard()).Draft;
        var second = CheckImage(first).Draft;

        second.Trees.Default.Nodes!.Select(n => n.Id).ShouldBe(first.Trees.Default.Nodes!.Select(n => n.Id));
    }

    [Fact]
    public void AValueNodeNamesARealPropertyShownAsItsKindAllows()
    {
        var check = CheckImage(WithTree("""
            { "kind": "stack", "children": [
              { "kind": "value", "property": "photographer", "as": "text" },
              { "kind": "value", "property": "asset", "as": "heading" },
              { "kind": "value", "property": "caption" }
            ] }
            """));

        Errors(check).ShouldContain("/trees/default/children/0/property: 'photographer' is not a value of field 'block.image'");
        Errors(check).ShouldContain("/trees/default/children/1/as: 'asset' is Asset: show it as image, video, audio, download, video-player; not 'heading'");
        Errors(check).ShouldContain("/trees/default/children/2/as");
    }

    [Fact]
    public void AChildrenNodeNamesOnlyFieldsTheChildRulesAllow()
    {
        var onImage = CheckImage(WithTree("""{ "kind": "children" }"""));
        onImage.Errors.ShouldContain(i => i.Message.Contains("allows no child fields"));

        var check = DisplayRules.Check("post.news", "full", WithTree("""
            { "kind": "stack", "children": [
              { "kind": "value", "property": "headline", "as": "heading" },
              { "kind": "children", "first": ["block.image"], "except": ["block.video"], "displays": { "block.image": "card", "block.quote": "default" }, "limit": 5 }
            ] }
            """), [NewsV1]);

        Errors(check).ShouldContain("/trees/default/children/1/except/0: Field 'post.news' does not allow 'block.video' as a child.");
        Errors(check).ShouldContain("/trees/default/children/1/displays/block.quote");
        check.Errors.Count().ShouldBe(2);
    }

    [Fact]
    public void OnlyAndExceptAreNotBothGiven()
    {
        var check = DisplayRules.Check("post.news", "teaser", WithTree("""{ "kind": "children", "only": ["block.image"], "except": ["block.paragraph"] }"""), [NewsV1]);

        Errors(check).ShouldContain("not both");
    }

    [Fact]
    public void AnUnknownKindIsAWarningAndStillSaves()
    {
        var check = CheckImage(WithTree("""{ "kind": "stack", "children": [ { "kind": "seo.related", "options": { "count": 3 } } ] }"""));

        check.HasErrors.ShouldBeFalse(Errors(check));
        check.Warnings.ShouldContain(w => w.Path == "/trees/default/children/0/kind" && w.Message.Contains("seo.related"));
    }

    [Fact]
    public void TokensAreTheStyleVocabularys()
    {
        var check = CheckImage(WithTree("""
            { "kind": "stack", "tokens": { "spacing": { "base": "sm", "md": "huge" }, "colour": "red", "tone": "muted" },
              "children": [ { "kind": "divider" } ] }
            """));

        Errors(check).ShouldContain("/trees/default/tokens/spacing/md");
        Errors(check).ShouldContain("/trees/default/tokens/colour");
        check.Errors.Count().ShouldBe(2);
    }

    [Fact]
    public void AnIdNamesOneNodeOfATree()
    {
        var check = CheckImage(WithTree("""
            { "kind": "stack", "id": "a", "children": [ { "kind": "divider", "id": "a" }, { "kind": "divider", "id": "bad id" } ] }
            """));

        Errors(check).ShouldContain("'a' appears twice");
        Errors(check).ShouldContain("/trees/default/children/1/id");
    }

    [Fact]
    public void ConditionsNameRealPropertiesAndCompareLikeWithLike()
    {
        var check = DisplayRules.Check("post.news", "card", WithTree("""
            { "kind": "value", "property": "headline", "as": "heading",
              "if": { "all": [ { "has-value": "kicker" }, { "equals": { "section": 3 } }, { "not": { "equals": { "section": "sports" } } } ] } }
            """), [NewsV1]);

        Errors(check).ShouldContain("/trees/default/if/all/0/has-value: 'kicker' is not a value");
        Errors(check).ShouldContain("/trees/default/if/all/1/equals/section: 'section' is Choice; compare it with a text.");
        check.Errors.Count().ShouldBe(2);
    }

    [Fact]
    public void AConditionIsExactlyOneThing()
    {
        var check = CheckImage(WithTree("""{ "kind": "divider", "if": { "has-value": "caption", "any": [] } }"""));

        Errors(check).ShouldContain("exactly one of");
    }

    [Fact]
    public void WhatEachKindHolds()
    {
        var check = CheckImage(WithTree("""
            { "kind": "stack", "children": [
              { "kind": "divider", "children": [ { "kind": "divider" } ] },
              { "kind": "media", "children": [ { "kind": "divider" } ] },
              { "kind": "text" },
              { "kind": "row", "limit": 3, "children": [ { "kind": "divider" } ] },
              { "kind": "link", "property": "caption", "children": [ { "kind": "divider" } ] },
              { "kind": "text", "text": { "en": "Photo:", "ar": "صورة:" } }
            ] }
            """));

        var errors = check.Errors.Select(e => e.Path).ToList();
        errors.ShouldContain("/trees/default/children/0/children");
        errors.ShouldContain("/trees/default/children/1/children");
        errors.ShouldContain("/trees/default/children/2/text");
        errors.ShouldContain("/trees/default/children/3");
        errors.ShouldContain("/trees/default/children/4/property"); // a link links to a Url value
        errors.Count.ShouldBe(5, Errors(check));
    }

    [Fact]
    public void ATreeHasAtMost200NodesAnd12Levels()
    {
        var wide = $$"""{ "kind": "stack", "children": [ {{string.Join(",", Enumerable.Repeat("""{ "kind": "divider" }""", DisplayRules.MaxNodes))}} ] }""";
        Errors(CheckImage(WithTree(wide))).ShouldContain($"at most {DisplayRules.MaxNodes} nodes");

        var deep = """{ "kind": "divider" }""";
        for (var i = 0; i < DisplayRules.MaxDepth; i++) deep = $$"""{ "kind": "stack", "children": [ {{deep}} ] }""";
        Errors(CheckImage(WithTree(deep))).ShouldContain($"at most {DisplayRules.MaxDepth} levels");
    }

    [Fact]
    public void ATitleIsGivenPerLanguage()
    {
        var check = CheckImage(ImageCard() with { Title = new Dictionary<string, string> { ["english"] = "Card" } });
        Errors(check).ShouldContain("/title/english");

        Errors(CheckImage(ImageCard() with { Title = new Dictionary<string, string>() })).ShouldContain("/title");
    }

    [Fact]
    public void TheRangeMustHoldAPublishedVersionAndEachIsChecked()
    {
        Errors(CheckImage(ImageCard("^3"), ImageV1, ImageV2)).ShouldContain("no published version in ^3");
        Errors(CheckImage(ImageCard("three"))).ShouldContain("not a range");
        Errors(DisplayRules.Check("block.image", "card", ImageCard(), [])).ShouldContain("no published version yet");

        var both = CheckImage(ImageCard("^1"), ImageV1, ImageV2);
        Errors(both).ShouldContain("'credit' is not a value of field 'block.image'. (field version 2)");

        var first = CheckImage(ImageCard("1"), ImageV1, ImageV2);
        first.HasErrors.ShouldBeFalse(Errors(first));
        first.CheckedThrough.ShouldBe(1);
    }

    [Fact]
    public void ARevisionFitsALaterVersionOnlyWhileItHasWhatItBinds()
    {
        var check = CheckImage(ImageCard());
        var revision = new DisplaySnapshot("block.image", "card", 1, check.Draft.Title, check.Draft.Fits!, check.CheckedThrough, check.Draft.Trees);

        DisplayRules.FitsVersion(revision, ImageV1).ShouldBeTrue();
        DisplayRules.FitsVersion(revision, ImageV2).ShouldBeFalse(); // version 2 removed the credit
        DisplayRules.FitsVersion(revision, ImageV1 with { Version = 3 }).ShouldBeTrue();
        DisplayRules.FitsVersion(revision with { Fits = "1" }, ImageV1 with { Version = 3 }).ShouldBeFalse();
    }

    [Fact]
    public void APageDisplayShowsEverySeoRoleInEveryTree()
    {
        var draft = WithTree("""{ "kind": "stack", "children": [ { "kind": "value", "property": "summary", "as": "text" } ] }""") with
        {
            Trees = new DisplayTrees(
                NodeOf("""{ "kind": "stack", "children": [ { "kind": "value", "property": "headline", "as": "heading" } ] }"""),
                Mobile: NodeOf("""{ "kind": "value", "property": "summary", "as": "text" }"""))
        };

        var saved = DisplayRules.Check("post.news", "full", draft, [NewsV1]);
        saved.HasErrors.ShouldBeFalse(Errors(saved));
        saved.Warnings.ShouldContain(w => w.Path == "/trees/mobile" && w.Message.Contains("title"));

        var publishing = DisplayRules.Check("post.news", "full", draft, [NewsV1], publishing: true);
        publishing.Errors.Select(e => e.Path).ShouldBe(["/trees/mobile"]);

        DisplayRules.Check("post.news", "card", draft, [NewsV1], publishing: true).HasErrors.ShouldBeFalse();
    }

    [Fact]
    public void AFormatIsAPageDisplayAndShowsTheSameRoles()
    {
        DisplayRules.IsPageKey("full").ShouldBeTrue();
        DisplayRules.IsPageKey("full-visual").ShouldBeTrue();
        DisplayRules.IsPageKey("full-").ShouldBeFalse();
        DisplayRules.IsPageKey("fullscreen").ShouldBeFalse();
        DisplayRules.IsPageKey("card").ShouldBeFalse();

        var draft = WithTree("""{ "kind": "stack", "children": [ { "kind": "value", "property": "summary", "as": "text" } ] }""");
        var publishing = DisplayRules.Check("post.news", "full-skim", draft, [NewsV1], publishing: true);
        publishing.HasErrors.ShouldBeTrue();
        publishing.Errors.ShouldContain(e => e.Message.Contains("full-skim"));
    }

    [Fact]
    public void ADeviceUsesTheNearestTree()
    {
        var a = NodeOf("""{ "kind": "divider", "id": "default" }""");
        var m = NodeOf("""{ "kind": "divider", "id": "mobile" }""");
        var d = NodeOf("""{ "kind": "divider", "id": "desktop" }""");

        var trees = new DisplayTrees(a, Mobile: m, Desktop: d);
        trees.For(Device.Amp).ShouldBe(m);
        trees.For(Device.Tablet).ShouldBe(d);
        new DisplayTrees(a).For(Device.Amp).ShouldBe(a);
        new DisplayTrees(a).For(Device.Tablet).ShouldBe(a);
    }

    [Theory]
    [InlineData("^3", 3, null)]
    [InlineData("2", 2, 2)]
    [InlineData("2-5", 2, 5)]
    public void FitsParse(string text, int from, int? to)
    {
        var fits = DisplayFits.Parse(text)!.Value;
        fits.ShouldBe(new DisplayFits(from, to));
        fits.ToString().ShouldBe(text);
    }

    [Theory]
    [InlineData("")]
    [InlineData("^0")]
    [InlineData("5-2")]
    [InlineData("^-1")]
    public void FitsRefuse(string text) => DisplayFits.Parse(text).ShouldBeNull();

    [Fact]
    public void KeysAreLowercaseWords()
    {
        DisplayRules.IsKey("list-item").ShouldBeTrue();
        DisplayRules.IsKey("List").ShouldBeFalse();
        Should.Throw<DomainException>(() => DisplayRules.CheckKey("card.x"));
    }

    [Fact]
    public void TabsHoldOnlyTitledTabPages()
    {
        var good = CheckImage(WithTree("""
            { "kind": "tabs", "children": [
              { "kind": "tab", "label": { "en": "Photo", "ar": "الصورة" }, "children": [ { "kind": "value", "property": "asset", "as": "image" } ] },
              { "kind": "tab", "label": { "en": "Words" }, "children": [ { "kind": "value", "property": "caption", "as": "text" } ] } ] }
            """));
        good.HasErrors.ShouldBeFalse(Errors(good));
        good.Draft.Trees.Default.Nodes![0].Label!["ar"].ShouldBe("الصورة");

        var linked = CheckImage(WithTree("""
            { "kind": "link", "children": [ { "kind": "stack", "children": [
              { "kind": "tabs", "children": [ { "kind": "tab", "label": { "en": "A" }, "children": [ { "kind": "divider" } ] } ] } ] } ] }
            """));
        linked.HasErrors.ShouldBeFalse(Errors(linked));
        linked.Warnings.ShouldContain(w => w.Path == "/trees/default/children" && w.Message.StartsWith("A link can't hold tabs"));

        var bad = Errors(CheckImage(WithTree("""
            { "kind": "stack", "children": [
              { "kind": "tab", "label": { "en": "Alone" }, "children": [ { "kind": "divider" } ] },
              { "kind": "tabs", "children": [ { "kind": "divider" }, { "kind": "tab", "children": [ { "kind": "divider" } ] } ] } ] }
            """)));
        bad.ShouldContain("/trees/default/children/0/kind: A tab page stands directly in a tabs node.");
        bad.ShouldContain("/trees/default/children/1/children/0/kind: A tabs node holds only tab pages");
        bad.ShouldContain("/trees/default/children/1/children/1/label: A tab page needs its title");
    }

    [Fact]
    public void ANodeInAGridMaySpanItsColumns()
    {
        static string Grid(string columns, string span) =>
            "{ \"kind\": \"grid\"" + columns + ", \"children\": [ { \"kind\": \"value\", \"property\": \"asset\", \"as\": \"image\" }, "
            + "{ \"kind\": \"value\", \"property\": \"caption\", \"as\": \"text\", \"tokens\": { \"span\": " + span + " } } ] }";
        const string Four = ", \"tokens\": { \"columns\": \"4\" }", At = "/trees/default/children/1/tokens/span";

        foreach (var span in new[] { "\"3\"", "\"4\"", "\"full\"", "{ \"base\": \"full\", \"md\": \"3\" }" })
        {
            var good = CheckImage(WithTree(Grid(Four, span)));
            good.HasErrors.ShouldBeFalse(Errors(good));
            good.Warnings.ShouldNotContain(w => w.Path == At);
            good.Draft.Trees.Default.Nodes![1].Tokens!.ShouldContainKey("span");
        }

        CheckImage(WithTree(Grid(Four, "\"6\""))).Warnings.ShouldContain(w => w.Path == At && w.Message.StartsWith("It spans 6 columns and its grid has 4"));
        CheckImage(WithTree(Grid("", "\"3\""))).Warnings.ShouldContain(w => w.Path == At && w.Message.Contains("its grid has 1"));
        CheckImage(WithTree(Grid(", \"tokens\": { \"columns\": { \"base\": \"1\", \"md\": \"4\" } }", "\"3\""))).Warnings.ShouldNotContain(w => w.Path == At);
        Errors(CheckImage(WithTree(Grid(Four, "\"13\"")))).ShouldContain($"{At}: Token 'span' is one of");
        Errors(CheckImage(WithTree(Grid(Four, "{ \"md\": \"wide\" }")))).ShouldContain($"{At}/md: Token 'span' is one of");

        var outside = CheckImage(WithTree(Grid(Four, "\"3\"").Replace("\"grid\"", "\"stack\"")));
        outside.HasErrors.ShouldBeFalse(Errors(outside));
        outside.Warnings.ShouldContain(w => w.Path == At && w.Message.StartsWith("A column span works only directly inside a grid"));
    }
}
