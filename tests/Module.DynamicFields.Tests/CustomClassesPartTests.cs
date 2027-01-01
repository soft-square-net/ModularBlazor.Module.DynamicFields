using Bunit;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>The Style step's custom classes: the default names shown, the typed ones kept in the draft, a wrong one marked.</summary>
public sealed class CustomClassesPartTests : BunitContext
{
    public CustomClassesPartTests() => Services.AddLocalization();

    private static FieldBuilderState State() => FieldBuilderState.From("post.news", new FieldDraft
    {
        Title = "News", SchemaType = "NewsArticle", CanBeRoot = true, CustomClasses = "lead",
        Properties = [new FieldProperty { Key = "headline", Label = "Headline", Kind = PropertyKind.Text, CustomClasses = "big" }], Style = [], Children = []
    });

    [Fact]
    public void ShowsTheDefaultsAndKeepsWhatIsTyped()
    {
        var state = State();
        var changes = 0;
        var cut = Render<CustomClassesPart>(p => p.Add(x => x.State, state).Add(x => x.Changed, () => changes++));

        cut.FindAll("td code").Select(c => c.TextContent).ShouldBe(["post-news", "post-news-headline"]);
        cut.FindAll("input").Select(i => i.GetAttribute("value")).ShouldBe(["lead", "big"]);

        cut.Find("#fb-classes-field").Input("lead wide");
        cut.Find("#fb-classes-0").Input(" ");
        changes.ShouldBe(2);
        var draft = state.ToDraft();
        draft.CustomClasses.ShouldBe("lead wide");
        draft.Properties.Single().CustomClasses.ShouldBeNull();
    }

    [Fact]
    public void ANameThatIsNotAClassIsMarked()
    {
        var cut = Render<CustomClassesPart>(p => p.Add(x => x.State, State()));

        cut.Find("#fb-classes-0").Input("ok <b>");

        cut.Find("#fb-classes-0").GetAttribute("aria-invalid").ShouldBe("true");
        cut.Find("#fb-classes-0-bad").TextContent.ShouldContain("<b>");
    }
}
