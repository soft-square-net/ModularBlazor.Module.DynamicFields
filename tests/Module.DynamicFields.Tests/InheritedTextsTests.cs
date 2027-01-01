using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// MD2 in the edit form: an empty caption, alt or credit of a set file shows Media's text greyed ("From Media"), a filled
/// one can go back to it ("Use Media's"), and a required alt is satisfied by either side.
/// </summary>
public sealed class InheritedTextsTests : BunitContext
{
    private sealed class Catalog : IModuleDialogs
    {
        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool IsAvailable(string dialogId) => false;
    }

    private const string File = "0193a000-0000-7000-8000-000000000001";

    private sealed class Media(bool knows = true) : IMediaAssetTexts
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>> GetAsync(
            IReadOnlyList<string> fileIds, CancellationToken cancellationToken = default)
        {
            Calls++;
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> result = knows
                ? new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>
                {
                    [File] = new Dictionary<string, IReadOnlyDictionary<string, string>>
                    {
                        ["en"] = new Dictionary<string, string> { ["alt"] = "A crowded platform", ["caption"] = "Line 4 opens" },
                        ["ar"] = new Dictionary<string, string> { ["alt"] = "رصيف مزدحم" }
                    }
                }
                : new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>();
            return Task.FromResult(result);
        }
    }

    public InheritedTextsTests()
    {
        Services.AddLocalization();
        Services.AddSingleton<IModuleDialogs, Catalog>();
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Image() => new()
    {
        Key = "block.image",
        Version = 1,
        Title = "Image",
        SchemaType = "ImageObject",
        Properties =
        [
            new FieldProperty { Key = "image", Label = "Image", Kind = PropertyKind.Asset, Required = true, SchemaProperty = "contentUrl", Widget = "id" },
            new FieldProperty { Key = "alt", Label = "Alternative text", Kind = PropertyKind.Text, Required = true, SchemaProperty = "description" },
            new FieldProperty { Key = "caption", Label = "Caption", Kind = PropertyKind.Text, SchemaProperty = "caption" },
            new FieldProperty { Key = "credit", Label = "Credit", Kind = PropertyKind.Text, SchemaProperty = "creditText" }
        ],
        Style = [],
        Children = []
    };

    private static ContentEditorState State(object content, string language = "en") =>
        new(Image(), JsonSerializer.SerializeToElement(content), null) { Language = language };

    private static void Load(ContentEditorState state, IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> texts)
    {
        foreach (var (file, byLanguage) in texts) state.MediaTexts[file] = byLanguage;
    }

    private static ContentEditorState.ValueState Value(ContentEditorState state, string key) => state.Values.Single(v => v.Property.Key == key);

    [Fact]
    public void TheSlotsOfAFileAreFound()
    {
        var state = State(new { image = File });
        state.SlotOf("alt")!.Value.Asset.ShouldBe("image");
        state.SlotOf("image").ShouldBeNull();
        state.FilesWithSlots().ShouldBe([File]);
    }

    [Fact]
    public async Task AnEmptyRequiredAltIsSatisfiedByMediaOrUnknownTexts()
    {
        var state = State(new { image = File });
        state.MissingRequired().ShouldBeEmpty(); // Media's texts unknown: Content checks at publish

        Load(state, await new Media().GetAsync([File], Xunit.TestContext.Current.CancellationToken));
        state.Inherited(Value(state, "alt")).ShouldBe("A crowded platform");
        state.MissingRequired().ShouldBeEmpty();
    }

    [Fact]
    public async Task WithoutMediasTextTheAltIsRequired()
    {
        var state = State(new { image = File }, "fr");
        Load(state, await new Media().GetAsync([File], Xunit.TestContext.Current.CancellationToken));
        state.MissingRequired().ShouldContain(m => m.Path == "/content/alt");
    }

    [Fact]
    public void WithoutAFileTheAltIsRequired() =>
        State(new { caption = "x" }).MissingRequired().ShouldContain(m => m.Path == "/content/alt");

    [Fact]
    public async Task ACultureFallsBackToItsLanguage()
    {
        var state = State(new { image = File }, "ar-EG");
        Load(state, await new Media().GetAsync([File], Xunit.TestContext.Current.CancellationToken));
        state.Inherited(Value(state, "alt")).ShouldBe("رصيف مزدحم");
        state.Inherited(Value(state, "caption")).ShouldBeNull();
    }

    [Fact]
    public void AnEmptySlotShowsMediasTextAndIsDescribedByIt()
    {
        var media = new Media();
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { image = File })).Add(x => x.MediaTextSource, media));
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("A crowded platform"));

        var alt = cut.FindAll("input").Single(i => i.Id?.EndsWith("-alt") == true);
        alt.GetAttribute("placeholder").ShouldBe("A crowded platform");
        var note = cut.Find($"#{alt.GetAttribute("aria-describedby")!.Split(' ')[^1]}"); // after the help text's id
        note.ClassList.ShouldContain("df-inherited");
        note.TextContent.ShouldContain("From Media:");
        media.Calls.ShouldBe(1);
    }

    [Fact]
    public void AnOverrideCanGoBackToMedias()
    {
        var state = State(new { image = File, caption = "My caption" });
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state).Add(x => x.MediaTextSource, new Media()));
        var button = cut.WaitForElement("button[aria-label*='Caption']");
        button.TextContent.ShouldBe("Use Media's");

        button.Click();
        Value(state, "caption").Text.ShouldBe("");
        state.Content().ContainsKey("caption").ShouldBeFalse(); // saved empty: the published post takes Media's
    }

    [Fact]
    public void WithoutMediaTheNoteSaysThePostTakesMediasText()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { image = File })).Add(x => x.MediaTextSource, new Media(knows: false)));
        cut.Markup.ShouldContain("the published post takes Media's text");
    }

    [Fact]
    public void AFieldWithoutFilesShowsNoNotes()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, State(new { caption = "x" })).Add(x => x.MediaTextSource, new Media()));
        cut.FindAll(".df-inherited").ShouldBeEmpty();
    }

    [Fact]
    public void MediasAnswerIsReadPerFileAndLanguage()
    {
        var body = JsonSerializer.SerializeToElement(new[]
        {
            new { fileId = File, texts = new[] { new { language = "en", altText = "Alt", caption = (string?)null, credit = " Agency " } } }
        });
        var texts = MediaApiAssetTexts.Parse(body);
        texts[File]["en"]["alt"].ShouldBe("Alt");
        texts[File]["en"]["credit"].ShouldBe("Agency");
        texts[File]["en"].ContainsKey("caption").ShouldBeFalse();
    }
}
