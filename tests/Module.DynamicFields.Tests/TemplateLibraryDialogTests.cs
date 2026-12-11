using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The template library's dialogs (plan L1): pick-display (picker:display) and save-display-draft
/// (editor:display-draft). Arabic first and RTL, each refuses a user without DynamicFields' own permission (no API call),
/// and the save dialog sends the draft and closes with the new key.
/// </summary>
public sealed class TemplateLibraryDialogTests : BunitContext
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed class Permissions(params string[] held) : IUserPermissions
    {
        public bool IsLoaded => true;
        public bool Has(string permission) => held.Contains(permission);
        public bool HasAny(IEnumerable<string> permissions) => permissions.Any(Has);
        public event Action? Changed { add { } remove { } }
    }

    private sealed class Reference(object? parameters) : IDialogReference
    {
        public string Id => "test";
        public JsonElement? Parameters { get; } = DialogResult.ToJson(parameters);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(Json) : default;
        public object? Closed { get; private set; }
        public bool Canceled { get; private set; }
        public void Close(object? data = null) => Closed = data;
        public void Cancel() => Canceled = true;
    }

    private sealed class Api : HttpMessageHandler
    {
        public List<(string Method, string Path, string? Body)> Calls { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Calls.Add((request.Method.Method, path, request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            object body = (request.Method.Method, path) switch
            {
                ("POST", "/api/dynamicfields/fields/block.image/displays") => new
                {
                    field = "block.image", key = "side-by-side", isDraft = true, revision = 0,
                    title = new Dictionary<string, string> { ["ar"] = "جنبًا إلى جنب", ["en"] = "Side by side" },
                    trees = new { @default = new { kind = "stack" } }, latestRevision = 0, hasDraftChanges = true, revisions = Array.Empty<object>(),
                    createdBy = "designer-1", createdAt = DateTimeOffset.UnixEpoch, updatedAt = DateTimeOffset.UnixEpoch, version = 1,
                    warnings = Array.Empty<object>()
                },
                (_, "/api/dynamicfields/fields/block.image/displays") => new object[]
                {
                    Summary("card", new() { ["ar"] = "بطاقة", ["en"] = "Card" }, "starter"),
                    Summary("mine", new() { ["en"] = "Mine only" }, "mine", published: false),
                },
                _ => new { }
            };
            return new HttpResponseMessage(path.EndsWith("/displays", StringComparison.Ordinal) && request.Method == HttpMethod.Post ? HttpStatusCode.Created : HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, Json), Encoding.UTF8, "application/json")
            };
        }

        private static object Summary(string key, Dictionary<string, string> title, string origin, bool published = true) => new
        {
            field = "block.image", key, title, latestRevision = published ? 1 : 0, hasDraftChanges = !published,
            updatedAt = DateTimeOffset.UnixEpoch, version = 1, origin, published, tags = new[] { "photo" }
        };
    }

    private readonly Api _api = new();

    public TemplateLibraryDialogTests()
    {
        Services.AddLocalization();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
    }

    private IRenderedComponent<TDialog> Open<TDialog>(Reference reference, params string[] held) where TDialog : IComponent
    {
        Services.AddSingleton<IUserPermissions>(new Permissions(held));
        return Render<CascadingValue<IDialogReference>>(p => p
            .Add(c => c.Value, reference)
            .AddChildContent<TDialog>()).FindComponent<TDialog>();
    }

    private static SaveDraftParameters SaveParameters() => new(
        "block.image",
        Tree: JsonSerializer.SerializeToElement(new { kind = "stack", children = new object[] { new { kind = "value", property = "asset", @as = "image" } } }, Json),
        Title: new Dictionary<string, string> { ["ar"] = "جنبًا إلى جنب", ["en"] = "Side by side" },
        Tags: ["long-read"]);

    // ---- declarations ----

    [Fact]
    public void BothDialogsDeclareTheirIdsCapabilitiesAndPermissions()
    {
        var pick = typeof(PickDisplayDialog).GetCustomAttribute<ClientDialogAttribute>()!;
        pick.Id.ShouldBe("Module.DynamicFields/pick-display");
        pick.Provides.ShouldBe(["picker:display"]);
        pick.Permissions.ShouldBe(["dynamicfields.read"]);
        pick.Title.ShouldBe("اختر قالبًا"); // Arabic first

        var save = typeof(SaveDisplayDraftDialog).GetCustomAttribute<ClientDialogAttribute>()!;
        save.Id.ShouldBe("Module.DynamicFields/save-display-draft");
        save.Provides.ShouldBe(["editor:display-draft"]);
        save.Permissions.ShouldBe(["dynamicfields.displays.draft", "dynamicfields.displays"]);
    }

    // ---- refusals ----

    [Fact]
    public void ThePickerRefusesAUserWithoutReadAndCallsNothing()
    {
        var dialog = Open<PickDisplayDialog>(new Reference(new PickerParameters(Values: ["block.image"])));

        dialog.Find(".df-library-refused").TextContent.ShouldContain("dynamicfields.read");
        dialog.Find(".mud-dialog-actions .mud-button-primary").HasAttribute("disabled").ShouldBeTrue();
        _api.Calls.ShouldBeEmpty();
    }

    [Fact]
    public void TheCallersCultureAndDirectionWin()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var dialog = Open<SaveDisplayDraftDialog>(new Reference(SaveParameters() with { Culture = "en", Dir = "ltr" }), "dynamicfields.displays.draft");

        dialog.Find(".df-library").GetAttribute("dir").ShouldBe("ltr");
        dialog.Find(".df-library").GetAttribute("lang").ShouldBe("en");
    }

    [Fact]
    public void TheSaveDialogRefusesAUserWithoutTheDraftPermissionAndCallsNothing()
    {
        var reference = new Reference(SaveParameters());
        var dialog = Open<SaveDisplayDraftDialog>(reference, "dynamicfields.read", "contentdesigner.arrange");

        dialog.Find(".df-library-refused").TextContent.ShouldContain("dynamicfields.displays.draft");
        dialog.Find(".mud-dialog-actions .mud-button-primary").HasAttribute("disabled").ShouldBeTrue();
        _api.Calls.ShouldBeEmpty();
        reference.Closed.ShouldBeNull();
    }

    // ---- the picker ----

    [Fact]
    public void ThePickerOpensInRtlAndListsTheFieldsDisplaysArabicFirst()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var reference = new Reference(new PickerParameters(Values: ["block.image"]));
        var dialog = Open<PickDisplayDialog>(reference, "dynamicfields.read");

        dialog.WaitForAssertion(() => dialog.FindAll(".df-library-card").Count.ShouldBe(2));
        dialog.Find(".df-library").GetAttribute("dir").ShouldBe("rtl");
        dialog.FindAll(".df-library-title").Select(t => t.TextContent).ShouldBe(["بطاقة", "Mine only"]);

        dialog.FindAll(".df-library-card")[0].Click();
        dialog.Find(".mud-dialog-actions .mud-button-primary").Click();
        var result = reference.Closed.ShouldBeOfType<PickerResult>();
        result.Ids.ShouldBe(["block.image/card"]);
        result.Items.Single().Text.ShouldBe("بطاقة");
    }

    // ---- the save dialog ----

    [Fact]
    public void SavingCreatesADraftAndClosesWithItsKey()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        var reference = new Reference(SaveParameters());
        var dialog = Open<SaveDisplayDraftDialog>(reference, "dynamicfields.read", "dynamicfields.displays.draft");

        dialog.Find(".df-library").GetAttribute("dir").ShouldBe("rtl");
        dialog.Find("#sd-desc-ar").Change("الصورة بجانب النص");
        dialog.Find(".mud-dialog-actions .mud-button-primary").Click();

        dialog.WaitForAssertion(() => reference.Closed.ShouldNotBeNull());
        var result = reference.Closed.ShouldBeOfType<SaveDraftResult>();
        result.ShouldBe(result with { Field = "block.image", Key = "side-by-side", Id = "block.image/side-by-side", Published = false });
        var (method, path, body) = _api.Calls.Single();
        (method, path).ShouldBe(("POST", "/api/dynamicfields/fields/block.image/displays"));
        using var sent = JsonDocument.Parse(body!);
        var draft = sent.RootElement.GetProperty("draft");
        draft.GetProperty("title").GetProperty("ar").GetString().ShouldBe("جنبًا إلى جنب");
        draft.GetProperty("description").GetProperty("ar").GetString().ShouldBe("الصورة بجانب النص");
        draft.GetProperty("tags")[0].GetString().ShouldBe("long-read");
        draft.GetProperty("trees").GetProperty("default").GetProperty("kind").GetString().ShouldBe("stack");
    }

    // ---- the rules ----

    [Fact]
    public void TheArabicTitleWinsInTheArabicUi()
    {
        var title = new Dictionary<string, string> { ["en"] = "Side by side", ["ar"] = "جنبًا إلى جنب" };

        DisplayLibrary.TitleOf(title, "side-by-side", CultureInfo.GetCultureInfo("ar")).ShouldBe("جنبًا إلى جنب");
        DisplayLibrary.TitleOf(title, "side-by-side", CultureInfo.GetCultureInfo("en")).ShouldBe("Side by side");
        // A UI in another language still prefers Arabic, the designer's default, then English, then the key.
        DisplayLibrary.TitleOf(title, "side-by-side", CultureInfo.GetCultureInfo("fr")).ShouldBe("جنبًا إلى جنب");
        DisplayLibrary.TitleOf(null, "side-by-side", CultureInfo.GetCultureInfo("ar")).ShouldBe("side-by-side");
    }

    [Theory]
    [InlineData(0, "ar", "No templates", "٠")]
    [InlineData(1, "ar", "One template", "١")]
    [InlineData(2, "ar", "Two templates", "٢")]
    [InlineData(3, "ar", "{0} templates (3 to 10)", "٣")]
    [InlineData(12, "ar", "{0} templates", "١٢")]
    [InlineData(100, "ar", "{0} templates (hundreds)", "١٠٠")]
    [InlineData(3, "en", "{0} templates", "3")]
    [InlineData(1, "en", "One template", "1")]
    public void ThePickerCountsInArabicWithArabicIndicDigits(int count, string culture, string text, string number)
    {
        DisplayLibrary.TemplateCount(count, CultureInfo.GetCultureInfo(culture)).ShouldBe((text, number));
    }

    [Theory]
    [InlineData("صوره", "صورة")]
    [InlineData("اسلام", "إسلام")]
    [InlineData("مستشفى", "مستشفي")]
    [InlineData("صُورَة", "صورة")]
    [InlineData("صــورة", "صورة")]
    public void ArabicSearchIgnoresTheUsualSpellingDifferences(string query, string text) =>
        DisplayLibrary.Fold(query).ShouldBe(DisplayLibrary.Fold(text));

    [Fact]
    public void TheOriginChipAndTheSearchFilterTheCards()
    {
        var displays = new[]
        {
            new DisplaySummaryDto { Key = "card", Title = new Dictionary<string, string> { ["ar"] = "صورة كبيرة" }, Origin = "starter" },
            new DisplaySummaryDto { Key = "mine", Title = new Dictionary<string, string> { ["en"] = "Mine" }, Origin = "mine", Tags = ["long-read"] },
        };

        DisplayLibrary.Filter(displays, "all", "صوره").Select(d => d.Key).ShouldBe(["card"]);
        DisplayLibrary.Filter(displays, "mine", null).Select(d => d.Key).ShouldBe(["mine"]);
        DisplayLibrary.Filter(displays, "all", "long").Select(d => d.Key).ShouldBe(["mine"]);
    }

    [Theory]
    [InlineData(null, "ar", "rtl")]
    [InlineData(null, "en", "ltr")]
    [InlineData(null, "", "rtl")]
    [InlineData("ltr", "ar", "ltr")]
    public void DialogsOpenInRtlUnlessTheUiIsLtr(string? asked, string culture, string expected) =>
        DisplayLibrary.Direction(asked, CultureInfo.GetCultureInfo(culture)).ShouldBe(expected);
}
