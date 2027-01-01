using System.Net;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Share.All;
using soft.square.net.Module.DynamicFields.Builder;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The image field in the browser: the builder adds an image with its texts, the form shows it as one card, and the image
/// dialog chooses or uploads the picture, fills what the media library knows of it and hands the four values back. It
/// still works without the Media, Keywords and Storage modules.
/// </summary>
public sealed class ImageFieldTests : BunitContext
{
    private const string File = "0193a000-0000-7000-8000-000000000001";
    private const string Other = "0193a000-0000-7000-8000-000000000002";

    private sealed class Dialogs : IModuleDialogs
    {
        public List<(string Id, JsonElement Parameters)> Asked { get; } = [];
        public Func<string, JsonElement, DialogResult> Answer { get; set; } = (_, _) => DialogResult.Cancel();

        public HashSet<string> Installed { get; } =
            ["Module.Media/pick-asset", "Module.Storage/save-file", "Module.Keywords/pick-concepts", "Module.DynamicFields/edit-image"];

        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            var json = DialogResult.ToJson(parameters) ?? default;
            Asked.Add((dialogId, json));
            return Task.FromResult(Answer(dialogId, json));
        }

        public bool IsAvailable(string dialogId) => Installed.Contains(dialogId);

        public IReadOnlyList<ModuleDialogInfo> FindProviders(string capability) => capability switch
        {
            PickerCapabilities.Asset when Installed.Contains("Module.Media/pick-asset") =>
                [new ModuleDialogInfo("Module.Media/pick-asset", "Media", [PickerCapabilities.Asset])],
            PickerCapabilities.Keyword when Installed.Contains("Module.Keywords/pick-concepts") =>
                [new ModuleDialogInfo("Module.Keywords/pick-concepts", "Keywords", [PickerCapabilities.Keyword])],
            _ => []
        };
    }

    private sealed class Reference(object parameters) : IDialogReference
    {
        public string Id => "Module.DynamicFields/edit-image";
        public JsonElement? Parameters { get; } = DialogResult.ToJson(parameters);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web)) : default;
        public JsonElement? Result { get; private set; }
        public bool Canceled { get; private set; }
        public void Close(object? data = null) => Result = DialogResult.ToJson(data);
        public void Cancel() => Canceled = true;
    }

    /// <summary>The APIs the editor reads: concept names, Media's texts of files, Storage's preview links and file names.</summary>
    private sealed class Api : HttpMessageHandler
    {
        public List<string> Asked { get; } = [];

        /// <summary>Media's answer about the files (by default: it does not know them).</summary>
        public string Media { get; set; } = "[]";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Asked.Add(request.RequestUri.PathAndQuery);
            var body = path switch
            {
                "/api/keywords/concepts/lookup" => """[{ "id": 7, "name": "Elections" }]""",
                "/api/media/files" => Media,
                "/api/dynamicfields/content/validate-node" => """{ "valid": true, "issues": [], "warnings": [] }""",
                _ when path.EndsWith("/link", StringComparison.Ordinal) => """{ "url": "/dl/preview" }""",
                _ when path == $"/api/storage/items/{File}" =>
                    """{ "item": { "name": "queue.png", "size": 9421, "contentType": "image/png" }, "path": [], "versions": [] }""",
                _ => null
            };
            return Task.FromResult(body is null
                ? new HttpResponseMessage(HttpStatusCode.NotFound)
                : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }

    private readonly Dialogs _dialogs = new();
    private readonly Api _api = new();

    public ImageFieldTests()
    {
        Services.AddLocalization();
        Services.AddSingleton<IModuleDialogs>(_dialogs);
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Story() => new()
    {
        Key = "post.photo",
        Version = 1,
        Title = "Photo story",
        SchemaType = "NewsArticle",
        Properties =
        [
            new FieldProperty { Key = "headline", Label = "Headline", Kind = PropertyKind.Text },
            new FieldProperty { Key = "image", Label = "Image", Kind = PropertyKind.Asset, Accept = ["image/*"], SchemaProperty = "image" },
            new FieldProperty { Key = "imageAlt", Label = "Alternative text", Kind = PropertyKind.Text, Required = true },
            new FieldProperty { Key = "imageDescription", Label = "Description", Kind = PropertyKind.Text },
            new FieldProperty { Key = "imageKeywords", Label = "Keywords", Kind = PropertyKind.Keyword, Multiple = true }
        ],
        Style = [],
        Children = []
    };

    private static ContentEditorState State(object content, string language = "en") =>
        new(Story(), JsonSerializer.SerializeToElement(content), null) { Language = language };

    private IRenderedComponent<ContentEditorForm> Form(ContentEditorState state, Dictionary<string, string>? issues = null) =>
        Render<ContentEditorForm>(p => p.Add(x => x.State, state).Add(x => x.Issues, issues ?? []));

    private static bool Shows(IRenderedComponent<ContentEditorForm> cut, string key) =>
        cut.FindAll("[id]").Any(e => e.Id!.EndsWith($"-{key}-row", StringComparison.Ordinal));

    // ───────────── The form ─────────────

    [Fact]
    public void AnImagesTextsAreShownWithItInOneCard()
    {
        var layout = FormModeView.For(Story(), FormModeView.Full);

        layout.Items.Single(i => i.Property.Key == "image").Widget.ShouldBe(FormModeView.Image);
        layout.Items.Select(i => i.Property.Key).ShouldBe(["headline", "image"]);
        layout.WithImage.Keys.Order().ShouldBe(["imageAlt", "imageDescription", "imageKeywords"]);
        layout.WithImage.Values.Distinct().ShouldBe(["image"]);
        layout.Shows("imageDescription").ShouldBeTrue();
    }

    [Fact]
    public void TheCardSaysWhatTheImageHas()
    {
        var cut = Form(State(new { image = File, imageAlt = "A queue", imageKeywords = new[] { "7", "polling day" } }));

        Shows(cut, "image").ShouldBeTrue();
        Shows(cut, "imageAlt").ShouldBeFalse();
        Shows(cut, "imageDescription").ShouldBeFalse();
        cut.WaitForAssertion(() =>
        {
            var card = cut.Find(".df-image-card").TextContent;
            card.ShouldContain("A queue");
            card.ShouldContain("Elections · polling day");
            card.ShouldContain("Empty"); // no description yet
            card.ShouldContain("queue.png"); // the saved file's name, not only its id
        });
        cut.Find(".df-image-card button").TextContent.ShouldContain("Edit image");
    }

    [Fact]
    public void EditingTheImageOpensTheImageDialogAndTakesItsValuesBack()
    {
        var state = State(new { headline = "h", image = File, imageAlt = "A queue" });
        var cut = Form(state);
        _dialogs.Answer = (_, _) => DialogResult.Ok(new
        {
            content = new { headline = "not taken", image = Other, imageAlt = "A school", imageDescription = "Voters wait.", imageKeywords = new[] { "7" } },
            files = new[] { new { id = Other, name = "school.jpg" } },
            concepts = new Dictionary<string, string> { ["7"] = "Elections" }
        });

        cut.Find(".df-image-card button").Click();

        var (id, parameters) = _dialogs.Asked.Single();
        id.ShouldBe("Module.DynamicFields/edit-image");
        parameters.GetProperty("value").GetString().ShouldBe("image");
        parameters.GetProperty("definition").GetProperty("key").GetString().ShouldBe("post.photo");
        parameters.GetProperty("content").GetProperty("imageAlt").GetString().ShouldBe("A queue");

        state.Value("image")!.Text.ShouldBe(Other);
        state.Value("imageAlt")!.Text.ShouldBe("A school");
        state.Value("imageDescription")!.Text.ShouldBe("Voters wait.");
        state.Value("imageKeywords")!.Items.ShouldBe(["7"]);
        state.Value("headline")!.Text.ShouldBe("h"); // only the image and its texts come back
        cut.Find(".df-image-card").TextContent.ShouldContain("school.jpg");
    }

    [Fact]
    public void RemovingTheImageClearsItsTexts()
    {
        var state = State(new { image = File, imageAlt = "A queue", imageDescription = "Voters wait.", imageKeywords = new[] { "7" } });
        var cut = Form(state);

        cut.FindAll(".df-image-card button").Single(b => b.TextContent.Contains("Remove")).Click();

        state.Typed().Count.ShouldBe(0);
        cut.Find(".df-image-card button").TextContent.ShouldContain("Choose image");
    }

    [Fact]
    public void AProblemWithOneOfItsTextsShowsOnTheImage()
    {
        var cut = Form(State(new { image = File }), new() { ["/content/imageAlt"] = "The alternative text is required." });

        var row = cut.FindAll("[id]").Single(e => e.Id!.EndsWith("-image-row", StringComparison.Ordinal));
        row.ClassName!.ShouldContain("mud-input-error");
        row.TextContent.ShouldContain("The alternative text is required.");
    }

    [Fact]
    public void AnImageEditedAsAFileIdKeepsItsTextsOnRowsOfTheirOwn()
    {
        var field = Story();
        field.Properties.Single(p => p.Key == "image").Widget = "id";
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(field, null, null)));

        cut.FindAll(".df-image-card").ShouldBeEmpty();
        Shows(cut, "imageAlt").ShouldBeTrue();
        Shows(cut, "imageDescription").ShouldBeTrue();
    }

    [Fact]
    public void AWriterSeesTheFieldsTitleButNotItsSchemaWords()
    {
        var state = new ContentEditorState(Story(), null, null);
        Render<ContentEditorForm>(p => p.Add(x => x.State, state)).Find(".df-editor-type").TextContent.ShouldNotContain("schema.org");
    }

    [Fact]
    public void SomeoneWhoManagesFieldsSeesTheTechnicalLine()
    {
        var permissions = NSubstitute.Substitute.For<soft.square.net.ModularBlazor.Abstractions.Shell.IUserPermissions>();
        permissions.Has("dynamicfields.manage").Returns(true);
        Services.AddSingleton(permissions);
        var state = new ContentEditorState(Story(), null, null);
        Render<ContentEditorForm>(p => p.Add(x => x.State, state)).Find(".df-editor-type").TextContent.ShouldContain("schema.org");
    }

    // ───────────── The image dialog ─────────────

    private (IRenderedComponent<EditImageDialog> Cut, Reference Dialog) Open(object content, string culture = "en")
    {
        var dialog = new Reference(new { definition = Story(), value = "image", content, culture });
        var cut = Render<EditImageDialog>(p => p.AddCascadingValue<IDialogReference>(dialog));
        cut.WaitForAssertion(() => cut.FindAll(".df-image-edit").ShouldNotBeEmpty());
        return (cut, dialog);
    }

    private static void Press(IRenderedComponent<EditImageDialog> cut, string text) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == text).Click();

    [Fact]
    public void ThePickedImageBringsTheDescriptionAndKeywordsTheLibraryHas()
    {
        _dialogs.Answer = (_, _) => DialogResult.Ok(new
        {
            ids = new[] { File },
            items = new[] { new { id = File, text = "queue.jpg" } },
            files = new[]
            {
                new
                {
                    id = File, name = "queue.jpg", contentType = "image/jpeg",
                    media = new
                    {
                        texts = new[] { new { language = "en", description = "A queue" }, new { language = "ar", description = "طابور أمام المدرسة" } },
                        keywords = new[] { new { id = 7, nameEn = "Elections", nameAr = "الانتخابات" } }
                    }
                }
            }
        });
        var (cut, dialog) = Open(new { }, "ar");

        Press(cut, "Choose from library…");

        var (id, parameters) = _dialogs.Asked.Single();
        id.ShouldBe("Module.Media/pick-asset");
        parameters.GetProperty("accept").GetString().ShouldBe("image/*");
        cut.WaitForAssertion(() => cut.Find(".df-image-texts").InnerHtml.ShouldContain("طابور أمام المدرسة"));
        cut.Find(".df-chips-input").TextContent.ShouldContain("الانتخابات");

        Press(cut, "OK");

        var content = dialog.Result!.Value.GetProperty("content");
        content.GetProperty("image").GetString().ShouldBe(File);
        content.GetProperty("imageDescription").GetString().ShouldBe("طابور أمام المدرسة");
        content.GetProperty("imageKeywords")[0].GetString().ShouldBe("7");
        content.TryGetProperty("imageAlt", out _).ShouldBeFalse(); // left to inherit the library's (MD2)
        dialog.Result!.Value.GetProperty("concepts").GetProperty("7").GetString().ShouldBe("الانتخابات");
    }

    [Fact]
    public void OkAsksForTheAlternativeTextTheImageDoesNotHave()
    {
        _api.Media = $$"""[{ "fileId": "{{File}}", "texts": [] }]""";
        var (cut, dialog) = Open(new { image = File });
        cut.WaitForAssertion(() => _api.Asked.ShouldContain("/api/media/files"));

        Press(cut, "OK");

        dialog.Result.ShouldBeNull();
        cut.WaitForAssertion(() => cut.Find(".df-image-texts").TextContent.ShouldContain("required"));
    }

    [Fact]
    public void WithoutPickersTheFileIdIsTypedAndKeywordsAreWords()
    {
        _dialogs.Installed.Clear();
        var (cut, dialog) = Open(new { });

        cut.FindAll("button").ShouldNotContain(b => b.TextContent.Contains("Choose from library"));
        cut.FindAll(".df-upload").ShouldBeEmpty();
        cut.Find("input[aria-label='File id']").Change(File);
        cut.Find(".df-chips-typed input").Input("polling day, مدارس");
        cut.Find(".df-chips-typed input").KeyDown("Enter");

        Press(cut, "OK");

        var content = dialog.Result!.Value.GetProperty("content");
        content.GetProperty("image").GetString().ShouldBe(File);
        content.GetProperty("imageKeywords").EnumerateArray().Select(k => k.GetString()).ShouldBe(["polling day", "مدارس"]);
    }

    [Fact]
    public void AnImageCanBeUploaded()
    {
        _dialogs.Answer = (_, _) => DialogResult.Ok(new { id = Other, name = "school.png", size = 3, contentType = "image/png" });
        var (cut, dialog) = Open(new { });

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1, 2, 3], "school.png", contentType: "image/png"));

        cut.WaitForAssertion(() => _dialogs.Asked.ShouldNotBeEmpty());
        var (id, parameters) = _dialogs.Asked.Single();
        id.ShouldBe("Module.Storage/save-file");
        parameters.GetProperty("name").GetString().ShouldBe("school.png");
        parameters.GetProperty("base64").GetString().ShouldBe(Convert.ToBase64String([1, 2, 3]));
        parameters.GetProperty("preferPublic").GetBoolean().ShouldBeTrue(); // readers see it: a public folder opens first
        cut.WaitForAssertion(() => cut.Markup.ShouldContain("public folders"));
        Press(cut, "OK");
        dialog.Result!.Value.GetProperty("content").GetProperty("image").GetString().ShouldBe(Other);
    }

    [Fact]
    public void AFileThatIsNotAnImageIsNotUploaded()
    {
        var (cut, _) = Open(new { });

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromBinary([1], "notes.pdf", contentType: "application/pdf"));

        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldContain("notes.pdf"));
        _dialogs.Asked.ShouldBeEmpty();
    }

    [Fact]
    public void AsAFieldsEditorDialogItEditsTheWholeNodeAndHasTheServerCheckIt()
    {
        var dialog = new Reference(new { definition = Story(), content = new { headline = "h", image = File, imageAlt = "A queue" } });
        var cut = Render<EditImageDialog>(p => p.AddCascadingValue<IDialogReference>(dialog));
        cut.WaitForAssertion(() => cut.FindAll(".df-image-edit").ShouldNotBeEmpty());

        // The other values sit below the image; the image and its texts are not shown twice.
        var rows = cut.FindAll("[id]").Select(e => e.Id!).Where(id => id.EndsWith("-row", StringComparison.Ordinal)).ToList();
        rows.Count(id => id.EndsWith("-headline-row", StringComparison.Ordinal)).ShouldBe(1);
        rows.Count(id => id.EndsWith("-imageAlt-row", StringComparison.Ordinal)).ShouldBe(1);
        rows.ShouldNotContain(id => id.EndsWith("-image-row", StringComparison.Ordinal));

        Press(cut, "Save");

        cut.WaitForAssertion(() => dialog.Result.ShouldNotBeNull());
        var saved = dialog.Result!.Value;
        saved.GetProperty("field").GetString().ShouldBe("post.photo");
        saved.GetProperty("version").GetInt32().ShouldBe(1);
        saved.GetProperty("nodeId").GetString().ShouldNotBeNullOrEmpty();
        saved.GetProperty("content").GetProperty("headline").GetString().ShouldBe("h");
        saved.GetProperty("content").GetProperty("imageAlt").GetString().ShouldBe("A queue");
        _api.Asked.ShouldContain("/api/dynamicfields/content/validate-node");
    }

    // ───────────── The builder ─────────────

    private static readonly FieldBuilderState.ImageLabels Labels = new("Image", "Alternative text", "Description", "Keywords");

    [Fact]
    public void AddingAnImageAddsItsTextsBesideIt()
    {
        var builder = new FieldBuilderState { SchemaType = "NewsArticle" };

        var image = builder.AddImage(Labels, ["headline", "image"]);

        builder.Properties.Select(p => p.Key).ShouldBe(["image", "imageAlt", "imageDescription", "imageKeywords"]);
        image.SchemaProperty.ShouldBe("image");
        image.AcceptText.ShouldBe("image/*");
        builder.EffectiveWidget(image).ShouldBe(FormModeView.Image);
        builder.ImageOf(builder.Properties[2]).ShouldBe(image);
        var model = builder.Properties.Select(p => p.ToModel()).ToList();
        model[0].Widget.ShouldBeNull(); // the image widget is its default
        model[1].MaxLength.ShouldBe(250);
        model[2].Widget.ShouldBe("textarea");
        model[3].Kind.ShouldBe(PropertyKind.Keyword);
        model[3].Multiple.ShouldBe(true);
        // The image may be left out, so its alternative text is required only while it is set.
        builder.Properties[1].Required.ShouldBeFalse();
        builder.Properties[1].Rules.Required.On.ShouldBeTrue();
        builder.Properties[1].Rules.Required.Tests.ShouldHaveSingleItem().Key.ShouldBe("image");
        model[1].Rules.ShouldNotBeNull();

        builder.AddImage(Labels, ["headline", "image"]).Key.ShouldBe("image2");
        builder.Properties.Where(p => p.SchemaProperty == "image").ShouldHaveSingleItem();
    }

    [Fact]
    public void AddingAnImageWhereThereIsAPlainOneGivesItItsTexts()
    {
        // As a new post: it has an image value, with no texts yet.
        var builder = new FieldBuilderState { SchemaType = "NewsArticle" };
        var plain = new FieldBuilderState.PropertyRow
        {
            Key = "image", Label = "Image", Kind = PropertyKind.Asset, SchemaProperty = "image", Required = true
        };
        builder.Properties.Add(plain);
        builder.PlainImage.ShouldBe(plain);

        builder.AddImage(Labels, ["headline", "image"]).ShouldBe(plain);

        builder.Properties.Select(p => p.Key).ShouldBe(["image", "imageAlt", "imageDescription", "imageKeywords"]);
        plain.AcceptText.ShouldBe("image/*");
        builder.EffectiveWidget(plain).ShouldBe(FormModeView.Image);
        builder.Properties[1].Required.ShouldBeTrue(); // the image is required, so is its alternative text

        // It has its texts now: the button adds a second image.
        builder.PlainImage.ShouldBeNull();
        builder.AddImage(Labels, ["headline", "image"]).Key.ShouldBe("image2");
    }

    [Fact]
    public void AnImageContentsImageIsItsFile()
    {
        var builder = new FieldBuilderState { SchemaType = "ImageObject" };

        builder.AddImage(Labels, ["contentUrl", "image"]).SchemaProperty.ShouldBe("contentUrl");
    }

    [Fact]
    public void ChoosingTheImageWidgetAddsWhatTheImageLacks()
    {
        var builder = new FieldBuilderState { SchemaType = "CreativeWork" };
        var photo = new FieldBuilderState.PropertyRow { Key = "photo", Label = "Photo", Kind = PropertyKind.Asset };
        builder.Properties.Add(photo);
        builder.Properties.Add(new FieldBuilderState.PropertyRow { Key = "photoDescription", Label = "About", Kind = PropertyKind.Text });

        builder.ChooseWidget(photo, FormModeView.Image, Labels);

        photo.AcceptText.ShouldBe("image/*");
        builder.Properties.Select(p => p.Key).ShouldBe(["photo", "photoAlt", "photoKeywords", "photoDescription"]);
        builder.EffectiveWidget(photo).ShouldBe(FormModeView.Image);
        // The picker is still a choice, kept though the image widget is the default.
        builder.ChooseWidget(photo, "picker", Labels);
        photo.Widget.ShouldBe("picker");
        builder.EffectiveWidget(photo).ShouldBe("picker");
        builder.ImageOf(builder.Properties[1]).ShouldBeNull();
    }

    [Fact]
    public void AVideoTakesNoImageWidget()
    {
        var video = new FieldBuilderState.PropertyRow { Key = "clip", Kind = PropertyKind.Asset, AcceptText = "video/*", Widget = FormModeView.Image };

        FieldBuilderState.Fits(video, FormModeView.Image).ShouldBeFalse();
        video.ToModel().Widget.ShouldBeNull();
    }
}
