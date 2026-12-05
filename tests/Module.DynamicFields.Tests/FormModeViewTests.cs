using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// DynamicFields v2 P3 in the client: what an editor shows in a form mode, which mode it opens with, the builder's form
/// modes and index settings as they are sent, the preview window's live link, and where the user's mode is kept.
/// </summary>
public class FormModeViewTests
{
    private static FieldSnapshot Post(IReadOnlyList<FormMode>? modes = null, string? defaultMode = null, bool grouped = false) => new()
    {
        Key = "post.news",
        Version = 1,
        Title = "News post",
        SchemaType = "NewsArticle",
        CanBeRoot = true,
        Properties =
        [
            new FieldProperty { Key = "headline", Label = "Headline", Kind = PropertyKind.Text, Required = true, Group = grouped ? "main" : null },
            new FieldProperty { Key = "summary", Label = "Summary", Kind = PropertyKind.Text, Widget = "textarea", Group = grouped ? "seo" : null },
            new FieldProperty { Key = "section", Label = "Section", Kind = PropertyKind.Choice, Options = ["news", "sports"], Required = true, Group = grouped ? "main" : null },
            new FieldProperty { Key = "rating", Label = "Rating", Kind = PropertyKind.Integer, Widget = "slider", Group = grouped ? "main" : null }
        ],
        Style = [],
        Children = [],
        Groups = grouped ? [new PropertyGroup { Key = "main", Label = "Story" }, new PropertyGroup { Key = "seo", Label = "Search" }] : null,
        FormModes = modes,
        DefaultFormMode = defaultMode
    };

    private static FormMode Quick(bool style = true, IReadOnlyList<string>? groups = null) => new()
    {
        Key = "quick",
        Label = "Quick edit",
        Values = [new FormModeValue { Key = "section", Widget = "buttons" }, new FormModeValue { Key = "headline" }],
        Groups = groups,
        Style = style
    };

    [Fact]
    public void TheWholeFormShowsEveryValueInOrderWithItsOwnWidget()
    {
        var layout = FormModeView.For(Post(), FormModeView.Full);

        layout.Items.Select(i => $"{i.Property.Key}:{i.Widget}").ShouldBe(
            ["headline:input", "summary:textarea", "section:select", "rating:input"]); // a slider needs both limits
        layout.Style.ShouldBeTrue();
        layout.Hidden.ShouldBeEmpty();
    }

    [Fact]
    public void AModeShowsItsValuesInItsOrderWithItsWidgets()
    {
        var layout = FormModeView.For(Post([Quick(style: false)]), "quick");

        layout.Mode.ShouldBe("quick");
        layout.Items.Select(i => $"{i.Property.Key}:{i.Widget}").ShouldBe(["section:buttons", "headline:input"]);
        layout.Style.ShouldBeFalse();
        layout.Hidden.Select(p => p.Key).ShouldBe(["summary", "rating"]);
        layout.Shows("summary").ShouldBeFalse();
    }

    [Fact]
    public void AnUnknownModeIsTheWholeForm() =>
        FormModeView.For(Post([Quick()]), "gone").Mode.ShouldBe(FormModeView.Full);

    [Fact]
    public void GroupsFollowTheModesOrderAndAGroupNarrowsIt()
    {
        var mode = new FormMode
        {
            Key = "seo-first", Label = "SEO first", Groups = ["seo", "main"],
            Values = [new FormModeValue { Key = "headline" }, new FormModeValue { Key = "summary" }]
        };
        var field = Post([mode], grouped: true);

        var layout = FormModeView.For(field, "seo-first");
        layout.Sections.Select(s => s.Group!.Key).ShouldBe(["seo", "main"]);

        var seo = FormModeView.For(field, "seo-first", group: "seo");
        seo.Sections.ShouldHaveSingleItem().Group.ShouldBeNull(); // one section, no heading
        seo.Items.Single().Property.Key.ShouldBe("summary");
        seo.Style.ShouldBeFalse();
        seo.Hidden.ShouldBeEmpty(); // only the group's values count
    }

    [Theory]
    [InlineData(null, null, "full")]
    [InlineData(null, "quick", "quick")]
    [InlineData("full", "quick", "full")]
    [InlineData("gone", "quick", "quick")]
    [InlineData("quick", null, "quick")]
    public void AnEditorOpensWithTheUsersChoiceElseTheDefault(string? chosen, string? defaultMode, string expected) =>
        FormModeView.Resolve(Post([Quick()], defaultMode), chosen).ShouldBe(expected);

    [Fact]
    public void WidgetsMatchTheServersList()
    {
        foreach (var kind in Enum.GetValues<PropertyKind>())
            foreach (var multiple in new[] { false, true })
            {
                var server = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.FormModes.WidgetsFor(
                    Enum.Parse<soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.PropertyKind>(kind.ToString()), multiple);
                FormModeView.WidgetsFor(kind, multiple).ShouldBe(server, $"{kind} multiple={multiple}");
            }
    }

    // ---- the builder ----------------------------------------------------------------------------------------------

    private static FieldBuilderState Builder()
    {
        var state = new FieldBuilderState { Key = "post.news", Title = "News", SchemaType = "NewsArticle" };
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "headline", Label = "Headline", Required = true });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "section", Label = "Section", Kind = PropertyKind.Choice, OptionsText = "news\nsports" });
        return state;
    }

    [Fact]
    public void TheBuilderSendsModesWithoutWhatNoLongerFits()
    {
        var state = Builder();
        var mode = new FieldBuilderState.FormModeRow { Key = "quick", Label = "Quick" };
        mode.Values.Add(new FieldBuilderState.FormModeValueRow { Key = "section", Widget = "radios" });
        mode.Values.Add(new FieldBuilderState.FormModeValueRow { Key = "removed" });
        mode.Values.Add(new FieldBuilderState.FormModeValueRow { Key = "headline", Widget = "slider" });
        state.FormModes.Add(mode);
        state.FormModes.Add(new FieldBuilderState.FormModeRow { Key = "empty", Label = "Empty" }); // no value: not sent
        state.DefaultFormMode = "quick";

        var draft = state.ToDraft();

        var sent = draft.FormModes.ShouldHaveSingleItem();
        sent.Values.Select(v => $"{v.Key}:{v.Widget}").ShouldBe(["section:radios", "headline:"]);
        draft.DefaultFormMode.ShouldBe("quick");

        state.DefaultFormMode = "empty";
        state.ToDraft().DefaultFormMode.ShouldBeNull(); // not a mode that is sent

        var round = FieldBuilderState.From("post.news", draft);
        round.FormModes.ShouldHaveSingleItem().Values.Count.ShouldBe(2);
        round.DefaultFormMode.ShouldBe("quick");
    }

    [Fact]
    public void AValuesWidgetIsSentOnlyWhileItFits()
    {
        var state = Builder();
        var rating = new FieldBuilderState.PropertyRow { Key = "rating", Label = "Rating", Kind = PropertyKind.Integer, Widget = "slider" };
        state.Properties.Add(rating);
        state.ToDraft().Properties.Single(p => p.Key == "rating").Widget.ShouldBeNull(); // no limits yet

        rating.Minimum = 1;
        rating.Maximum = 5;
        state.ToDraft().Properties.Single(p => p.Key == "rating").Widget.ShouldBe("slider");

        rating.Kind = PropertyKind.Text; // the kind changed: the widget no longer fits
        state.ToDraft().Properties.Single(p => p.Key == "rating").Widget.ShouldBeNull();
    }

    [Fact]
    public void IndexingFollowsTheKindsRules()
    {
        var state = Builder();
        var section = state.Properties[1];

        section.SetIndexed(true);
        section.Index!.As.ShouldBe(IndexAs.Keyword);
        section.Index.Facet = true;
        section.Index.Sort = true;
        section.SetIndexAs(IndexAs.Exists);
        section.Index.Sort.ShouldBe(false); // exists does not sort
        section.Index.Facet.ShouldBe(true);

        state.IndexNameOf(section).ShouldBe("post.news.section");
        state.ToDraft().Properties.Single(p => p.Key == "section").Index!.As.ShouldBe(IndexAs.Exists);

        section.Kind = PropertyKind.Text; // set for another kind: not sent
        section.Indexed.ShouldBeFalse();
        state.ToDraft().Properties.Single(p => p.Key == "section").Index.ShouldBeNull();
    }

    [Fact]
    public void IndexProblemsAreFoundBeforeTheServer()
    {
        var state = Builder();
        foreach (var row in state.Properties) row.SetIndexed(true);
        state.Properties[0].Index!.Name = "author";
        state.Properties[1].Index!.Name = "author";
        state.IndexProblems().Count(p => p.Value is not null).ShouldBe(2);

        state.Properties[1].Index!.Name = "author.name";
        state.IndexProblems().ShouldContain(p => p.Problem.Contains("nest"));

        state.Properties[1].Index!.Name = "Bad Name";
        state.IndexProblems().ShouldContain(p => p.Value == "section");

        for (var i = 0; i < FieldBuilderState.MaxIndexedValues; i++)
        {
            var row = new FieldBuilderState.PropertyRow { Key = $"v{i}", Label = $"V{i}" };
            row.SetIndexed(true);
            state.Properties.Add(row);
        }
        state.IndexProblems().ShouldContain(p => p.Value == null);
    }

    [Fact]
    public void ABooleanCannotBeIndexed()
    {
        var flag = new FieldBuilderState.PropertyRow { Key = "breaking", Label = "Breaking", Kind = PropertyKind.Boolean };
        flag.SetIndexed(true);
        flag.Indexed.ShouldBeFalse();
        FieldBuilderState.CanFacet(IndexAs.Text).ShouldBeFalse();
        FieldBuilderState.CanSort(IndexAs.Exists).ShouldBeFalse();
    }

    [Fact]
    public void AModeKeyIsNeverFull()
    {
        var state = Builder();
        state.FreeModeKey("full").ShouldBe("full2");
        state.FormModes.Add(new FieldBuilderState.FormModeRow { Key = "quick" });
        state.FreeModeKey("quick").ShouldBe("quick2");
    }

    // ---- the preview window and the user's choice -------------------------------------------------------------------

    [Fact]
    public void ThePreviewFollowsTheDraftUntilTheBuilderCloses()
    {
        var session = FieldPreviewHub.Open();
        var seen = 0;
        FieldPreviewHub.Find(session.Id).ShouldBeSameAs(session);
        session.Changed += () => seen++;

        var state = Builder();
        session.Publish(state.ToSnapshot(), state.ToDraft());
        session.Snapshot!.Properties.Count.ShouldBe(2);

        FieldPreviewHub.Close(session);
        seen.ShouldBe(2);
        session.Ended.ShouldBeTrue();
        FieldPreviewHub.Find(session.Id).ShouldBeNull();
    }

    [Fact]
    public async Task TheChoiceIsKeptForTheSessionWithoutThePlatformsPreferences()
    {
        var preferences = new PlatformFormModePreferences(new EmptyServices());
        preferences.OnServer.ShouldBeFalse();

        (await preferences.SetAsync("post.test-session", "quick")).ShouldBeFalse(); // only this session keeps it
        (await preferences.GetAsync("post.test-session")).ShouldBe("quick");
        await preferences.SetAsync("post.test-session", null);
        (await preferences.GetAsync("post.test-session")).ShouldBeNull();
    }

    [Fact]
    public void ThePreferenceKeyIsThePlatformsOne()
    {
        FormModePreferenceKeys.Module.ShouldBe("dynamicfields");
        FormModePreferenceKeys.For("article.body").ShouldBe("form-mode:article.body");
    }

    private sealed class EmptyServices : IServiceProvider
    {
        public object? GetService(Type serviceType) => null;
    }
}
