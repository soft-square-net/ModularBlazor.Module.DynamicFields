using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// DynamicFields v2 P4: the checks the browser runs before saving (editor values and the builder's value settings), and
/// how the form shows them: aria-invalid, the message each control is described by, the summary, where the focus goes.
/// </summary>
public sealed class ContentChecksTests : BunitContext
{
    public ContentChecksTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Field() => new()
    {
        Key = "block.sample",
        Version = 1,
        Title = "Sample",
        SchemaType = "CreativeWork",
        Properties =
        [
            new FieldProperty { Key = "title", Label = "Title", Kind = PropertyKind.Text, Required = true, MinLength = 3, MaxLength = 5 },
            new FieldProperty { Key = "stars", Label = "Stars", Kind = PropertyKind.Integer, Minimum = 1, Maximum = 5 },
            new FieldProperty { Key = "link", Label = "Link", Kind = PropertyKind.Url, HelpText = "Where it is." },
            new FieldProperty { Key = "file", Label = "File", Kind = PropertyKind.Asset, Accept = ["image/*", ".pdf"] }
        ],
        Style = [],
        Children = []
    };

    private static ContentEditorState State(object content) =>
        new(Field(), JsonSerializer.SerializeToElement(content), null);

    private static string[] Messages(ContentEditorState state) =>
        [.. state.Checks().Select(c => $"{c.Path}: {string.Format(System.Globalization.CultureInfo.InvariantCulture, c.Text, c.Args)}")];

    [Fact]
    public void AValidContentHasNoProblems() =>
        Messages(State(new { title = "Four", stars = 3, link = "https://example.org" })).ShouldBeEmpty();

    [Fact]
    public void RequiredLengthsRangesAndFormatsAreChecked()
    {
        Messages(State(new { })).ShouldBe(["/content/title: Title is required."]);
        Messages(State(new { title = "ab", stars = "2.5", link = "ftp://x" })).ShouldBe(
        [
            "/content/title: Title has at least 3 characters.",
            "/content/stars: Stars is a whole number.",
            "/content/link: Link is an http or https address."
        ]);
        Messages(State(new { title = "abcdef", stars = 9 })).ShouldBe(
        [
            "/content/title: Title has at most 5 characters.",
            "/content/stars: Stars is at most 5."
        ]);
    }

    [Theory]
    [InlineData("a.png", "image/png", true)]
    [InlineData("a.PDF", null, true)]
    [InlineData("a.mp4", "video/mp4", false)]
    [InlineData("noname", null, true)] // nothing to judge by: the server decides
    public void AcceptReadsAContentTypeAFamilyOrAnExtension(string name, string? type, bool accepted) =>
        ContentChecks.Accepts(["image/*", ".pdf"], new PickedFile("f1", name, ContentType: type)).ShouldBe(accepted);

    [Fact]
    public void APickedFileOfAnotherTypeIsRefused()
    {
        var state = State(new { title = "Four", file = "f1" });
        Messages(state).ShouldBeEmpty(); // an unknown file is not judged
        state.Files["f1"] = new PickedFile("f1", "clip.mp4", ContentType: "video/mp4");
        Messages(state).ShouldHaveSingleItem().ShouldBe("/content/file: File takes only image/*, .pdf; clip.mp4 is not one of them.");
    }

    [Fact]
    public void ControlsWithAnIssueAreInvalidAndDescribedByTheirMessage()
    {
        var issues = new Dictionary<string, string> { ["/content/title"] = "Title is required." };
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { })).Add(x => x.Issues, issues));

        var title = cut.FindAll("input").Single(i => i.Id!.EndsWith("-title"));
        title.GetAttribute("aria-invalid").ShouldBe("true");
        cut.Find($"#{title.GetAttribute("aria-describedby")}").TextContent.ShouldContain("Title is required.");

        var link = cut.FindAll("input").Single(i => i.Id!.EndsWith("-link"));
        link.HasAttribute("aria-invalid").ShouldBeFalse();
        cut.Find($"#{link.GetAttribute("aria-describedby")}").TextContent.ShouldContain("Where it is.");

        cut.Find(".df-issue-summary").GetAttribute("role").ShouldBe("alert");
        cut.Instance.IssueTargets().ShouldHaveSingleItem().ShouldEndWith("-title-row");
    }

    [Fact]
    public void TheFocusGoesToTheFirstIssueInTheFormsOrderOnlyWhenAsked()
    {
        var issues = new Dictionary<string, string> { ["/content/link"] = "bad", ["/content/stars"] = "bad" };

        Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { })).Add(x => x.Issues, issues));
        JSInterop.Invocations.ShouldNotContain(i => i.Identifier == "document.querySelector");

        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { })).Add(x => x.Issues, issues)
            .Add(x => x.FocusOnIssues, true));
        cut.Instance.IssueTargets()[0].ShouldEndWith("-stars-row");
        var call = JSInterop.Invocations.Single(i => i.Identifier == "document.querySelector");
        call.Arguments[0]!.ToString()!.ShouldContain("-stars-row");
    }

    [Fact]
    public void TheBuilderNamesTheValueSettingsTheServerWouldRefuse()
    {
        var state = FieldBuilderState.From("block.sample", new FieldDraft
        {
            Title = "Sample", SchemaType = "CreativeWork", Properties = [], Style = [], Children = []
        });
        state.Properties.Add(new() { Key = "ok", Label = "Ok" });
        state.Properties.Add(new() { Key = "Bad Key", Label = "Bad" });
        state.Properties.Add(new() { Key = "ok", Label = "Again" });
        state.Properties.Add(new() { Key = "length", Label = "Length", MinLength = 9, MaxLength = 2 });
        state.Properties.Add(new() { Key = "pick", Label = "Pick", Kind = PropertyKind.Choice });
        state.Properties.Add(new() { Key = "file", Label = "File", Kind = PropertyKind.Asset, AcceptText = "image/*, jpg" });

        var problems = state.ValueProblems();

        problems.Select(p => p.Row.Label).ShouldBe(["Bad", "Again", "Length", "Pick", "File"]);
        string.Format(System.Globalization.CultureInfo.InvariantCulture, problems[^1].Text, problems[^1].Args).ShouldContain("'jpg'");
    }
}
