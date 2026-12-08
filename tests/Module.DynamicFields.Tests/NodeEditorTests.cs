using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The hosting hooks the Content Designer's E2 and E3 use: the editor opened on one value (focus) and read only, in the
/// edit-content dialog and in the inline node editor panel, and the panel's page-context contract (request, apply,
/// editing). Rendered with bUnit, the API stubbed.
/// </summary>
public sealed class NodeEditorTests : BunitContext
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static FieldSnapshot Field() => new()
    {
        Key = "block.image",
        Version = 2,
        Title = "Image",
        SchemaType = "ImageObject",
        Properties =
        [
            new FieldProperty { Key = "caption", Label = "Caption", Kind = PropertyKind.Text, Required = true },
            new FieldProperty { Key = "credit", Label = "Credit", Kind = PropertyKind.Text },
            new FieldProperty { Key = "image", Label = "Image", Kind = PropertyKind.Asset, Widget = "id" }
        ],
        Style = [],
        Children = [],
        FormModes = [new FormMode { Key = "quick", Label = "Quick edit", Values = [new FormModeValue { Key = "caption" }], Style = false }],
        DefaultFormMode = "quick"
    };

    private sealed class Api : HttpMessageHandler
    {
        public int Validations { get; private set; }
        public FieldSnapshot Served { get; set; } = Field();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            object body;
            if (request.RequestUri!.AbsolutePath.EndsWith("/content/validate-node", StringComparison.Ordinal))
            {
                Validations++;
                body = new ContentReport { Valid = true, Issues = [], Warnings = [] };
            }
            else
            {
                var empty = JsonSerializer.SerializeToElement(new { });
                body = new FieldVersionDto { Field = Served, PublishedBy = "me", ContentSchema = empty, StyleSchema = empty, Schema = empty };
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json")
            });
        }
    }

    private sealed class Context : IPageContext
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);
        public IReadOnlyDictionary<string, string> Values => _values;
        public string? Get(string key) => _values.GetValueOrDefault(key);
        public void Set(string key, string value) { _values[key] = value; Changed?.Invoke(); }
        public void Clear(string key) { if (_values.Remove(key)) Changed?.Invoke(); }
        public event Action? Changed;
    }

    private sealed class Reference(object parameters) : IDialogReference
    {
        public string Id => "Module.DynamicFields/edit-content";
        public JsonElement? Parameters { get; } = JsonSerializer.SerializeToElement(parameters, Json);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(Json) : default;
        public object? Closed { get; private set; }
        public void Close(object? data = null) => Closed = data ?? new object();
        public void Cancel() { }
    }

    private readonly Api _api = new();
    private readonly Context _context = new();

    public NodeEditorTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(_api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddSingleton<IPageContext>(_context);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    // ───────────── the mode an editor opens on a value with ─────────────

    [Fact]
    public void AValueTheModeHidesOpensTheWholeForm()
    {
        FormModeView.Resolve(Field(), null, "credit").ShouldBe(FormModeView.Full);
        FormModeView.Resolve(Field(), null, "caption").ShouldBe("quick");
        FormModeView.Resolve(Field(), "quick", "nope").ShouldBe("quick"); // an unknown value changes nothing
        FormModeView.Resolve(Field(), null, null).ShouldBe("quick");
    }

    // ───────────── the form ─────────────

    [Fact]
    public void ReadOnlyDisablesEveryValue()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field(), null, null)).Add(x => x.ReadOnly, true));
        var set = cut.Find("fieldset.df-form-set");
        set.HasAttribute("disabled").ShouldBeTrue();
        set.QuerySelector("legend")!.TextContent.ShouldBe("Image");
        cut.FindAll("fieldset.df-form-set input").Count.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void TheValueToOpenOnIsMarkedAndFocusable()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field(), null, null)).Add(x => x.Focus, "credit"));
        var row = cut.Find(".df-value--focus");
        row.GetAttribute("tabindex").ShouldBe("-1");
        row.GetAttribute("role").ShouldBe("group");
        row.GetAttribute("aria-label").ShouldBe("Credit");
        cut.FindAll(".df-value--focus").Count.ShouldBe(1);
        cut.Find("fieldset.df-form-set").HasAttribute("disabled").ShouldBeFalse();
    }

    // ───────────── the dialog ─────────────

    [Fact]
    public void TheDialogOpensOnAValueInAModeThatShowsIt()
    {
        var reference = new Reference(new { field = "block.image", content = new { caption = "A" }, focus = "credit" });
        var cut = Render<EditContentDialog>(p => p.AddCascadingValue<IDialogReference>(reference));
        cut.WaitForAssertion(() => cut.FindAll(".df-value--focus").Count.ShouldBe(1));
        cut.Find(".df-mode-switch select").GetAttribute("value").ShouldBe(FormModeView.Full); // quick hides the credit
        cut.FindAll(".mud-dialog-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["Cancel", "Save"]);
    }

    [Fact]
    public void AReadOnlyDialogOnlyCloses()
    {
        var reference = new Reference(new { field = "block.image", content = new { caption = "A" }, readOnly = true, reason = "Held by Sara" });
        var cut = Render<EditContentDialog>(p => p.AddCascadingValue<IDialogReference>(reference));
        cut.WaitForAssertion(() => cut.Find(".df-readonly-note").TextContent.ShouldBe("Held by Sara"));
        cut.Find("fieldset.df-form-set").HasAttribute("disabled").ShouldBeTrue();
        cut.FindAll(".mud-dialog-actions button").Select(b => b.TextContent.Trim()).ShouldBe(["Close"]);
    }

    // ───────────── the inline panel ─────────────

    private IRenderedComponent<NodeEditorPanel> Panel(NodeEditorRequest request)
    {
        _context.Set(NodeEditorKeys.Request, request.ToJson());
        var cut = Render<NodeEditorPanel>(p => p.Add(x => x.Context,
            new ContributionContext("Module.DynamicFields:node-editor", NodeEditorKeys.Request, request.ToJson())));
        cut.WaitForAssertion(() => cut.FindAll(".df-value").Count.ShouldBeGreaterThan(0));
        return cut;
    }

    private static NodeEditorRequest Request(string token = "t1", bool readOnly = false, string? reason = null, string? focus = null) =>
        new(token, "block.image", 2, JsonSerializer.SerializeToElement(new { caption = "Old" }), NodeId: "n1", PostId: "42",
            Culture: "ar", Focus: focus, ReadOnly: readOnly, Reason: reason);

    [Fact]
    public void ThePanelIsADockPanelOfTheValuesHostingPoint()
    {
        var panel = typeof(NodeEditorPanel).Assembly.GetCustomAttributes(typeof(DockPanelAttribute), false).Cast<DockPanelAttribute>()
            .Single(a => a.Component == typeof(NodeEditorPanel));
        panel.ForStudio.ShouldBe(NodeEditorKeys.Studio);
        panel.ForContext.ShouldBe([NodeEditorKeys.Request]);
    }

    [Fact]
    public void ThePanelShowsTheSwitcherAndTheUsersMode()
    {
        var cut = Panel(Request());
        cut.Find(".df-mode-switch select").GetAttribute("value").ShouldBe("quick"); // the field's default
        cut.FindAll(".df-value").Count.ShouldBe(1);
        cut.Find(".df-node-editor").GetAttribute("aria-label").ShouldBe("Values");
    }

    [Fact]
    public void ApplyAnswersTheCheckedValuesForTheRequest()
    {
        var cut = Panel(Request());
        cut.Find(".df-value input").Input("New");
        _context.Get(NodeEditorKeys.Editing).ShouldBe("t1"); // the host may take the lock now
        cut.Find(".df-node-editor__actions [aria-live]").TextContent.ShouldBe("Not applied yet.");

        cut.Find(".df-node-editor__actions button").Click();

        cut.WaitForAssertion(() => _context.Get(NodeEditorKeys.Apply).ShouldNotBeNull());
        _api.Validations.ShouldBe(1);
        var answer = NodeEditorAnswer.Parse(_context.Get(NodeEditorKeys.Apply))!;
        answer.Token.ShouldBe("t1");
        answer.Field.ShouldBe("block.image");
        answer.NodeId.ShouldBe("n1");
        answer.Content.GetProperty("caption").GetString().ShouldBe("New");
        cut.Find(".df-node-editor__actions button").HasAttribute("disabled").ShouldBeTrue(); // until the host answers

        // The host did not save (it cleared the answer, same request): Apply is offered again.
        _context.Clear(NodeEditorKeys.Apply);
        cut.WaitForAssertion(() => cut.Find(".df-node-editor__actions button").HasAttribute("disabled").ShouldBeFalse());
    }

    [Fact]
    public void ARequiredValueLeftEmptyIsNotApplied()
    {
        var cut = Panel(Request());
        cut.Find(".df-value input").Input("");
        cut.Find(".df-node-editor__actions button").Click();
        cut.WaitForAssertion(() => cut.Find(".df-value.mud-input-error").ShouldNotBeNull());
        _context.Get(NodeEditorKeys.Apply).ShouldBeNull();
        _api.Validations.ShouldBe(0);
    }

    [Fact]
    public void AReadOnlyRequestShowsTheReasonAndNoApply()
    {
        var cut = Panel(Request(readOnly: true, reason: "The post is read only now."));
        cut.Find(".df-readonly-note").TextContent.ShouldBe("The post is read only now.");
        cut.Find("fieldset.df-form-set").HasAttribute("disabled").ShouldBeTrue();
        cut.FindAll(".df-node-editor__actions").ShouldBeEmpty();
        cut.Find(".df-value input").Input("x");
        _context.Get(NodeEditorKeys.Editing).ShouldBeNull();
    }

    [Fact]
    public void ANewTokenShowsTheHostsValuesAgain()
    {
        var cut = Panel(Request());
        cut.Find(".df-value input").Input("Typed");
        var next = Request("t2") with { Content = JsonSerializer.SerializeToElement(new { caption = "Saved" }) };
        cut.Render(p => p.Add(x => x.Context, new ContributionContext("Module.DynamicFields:node-editor", NodeEditorKeys.Request, next.ToJson())));
        cut.WaitForAssertion(() => cut.Find(".df-value input").GetAttribute("value").ShouldBe("Saved"));
    }

    [Fact]
    public void UnappliedValuesAreSetAsADraftUntilTheyGo()
    {
        var cut = Panel(Request());
        _context.Get(NodeEditorKeys.Draft).ShouldBeNull();

        cut.Find(".df-value input").Input("New");
        var draft = NodeEditorDraft.Parse(_context.Get(NodeEditorKeys.Draft))!;
        draft.Token.ShouldBe("t1");
        draft.Content.GetProperty("caption").GetString().ShouldBe("New");
        _api.Validations.ShouldBe(0); // the host checks drafts, not the panel

        cut.FindAll(".df-node-editor__actions button")[1].Click(); // Cancel
        cut.WaitForAssertion(() => _context.Get(NodeEditorKeys.Draft).ShouldBeNull());
    }

    [Fact]
    public void TheDraftHoldsTheValuesAsTheyAreTyped()
    {
        var cut = Panel(Request());
        var drafts = new List<string?>();
        _context.Changed += () => drafts.Add(NodeEditorDraft.Parse(_context.Get(NodeEditorKeys.Draft))?.Content.GetProperty("caption").GetString());

        cut.Find(".df-value input").Input("ab"); // no change event, no blur: the user rests
        drafts.Last().ShouldBe("ab");
        cut.Find(".df-value input").Input("abc");
        drafts.Last().ShouldBe("abc");
        cut.Find(".df-node-editor__actions [aria-live]").TextContent.ShouldBe("Not applied yet.");

        cut.Find(".df-value input").Input("Old"); // back to the saved value: nothing left to check
        _context.Get(NodeEditorKeys.Draft).ShouldBeNull();
    }

    [Fact]
    public void AChosenValueIsInTheDraftAtOnce()
    {
        // A checkbox, a list of choices, a picker: only a change event, which Blazor does not bubble to the panel.
        var cut = Panel(Request(focus: "credit"));
        cut.Find(".df-mode-switch select").GetAttribute("value").ShouldBe(FormModeView.Full);
        cut.FindAll(".df-value input")[2].Change("file-7"); // the asset's id, taken when committed

        var draft = NodeEditorDraft.Parse(_context.Get(NodeEditorKeys.Draft)).ShouldNotBeNull();
        draft.Content.GetProperty("image").ToString().ShouldContain("file-7");
        _context.Get(NodeEditorKeys.Editing).ShouldBe("t1");
    }

    [Fact]
    public void ANewTokenClearsTheDraft()
    {
        var cut = Panel(Request());
        cut.Find(".df-value input").Input("Typed");
        _context.Get(NodeEditorKeys.Draft).ShouldNotBeNull();

        var next = Request("t2") with { Content = JsonSerializer.SerializeToElement(new { caption = "Saved" }) };
        cut.Render(p => p.Add(x => x.Context, new ContributionContext("Module.DynamicFields:node-editor", NodeEditorKeys.Request, next.ToJson())));
        cut.WaitForAssertion(() => _context.Get(NodeEditorKeys.Draft).ShouldBeNull());
    }

    [Fact]
    public void TheContractRoundTrips()
    {
        var request = Request(focus: "credit") with { Issues = new() { ["/content/caption"] = "Too long" } };
        var parsed = NodeEditorRequest.Parse(request.ToJson())!;
        parsed.Focus.ShouldBe("credit");
        parsed.Issues!["/content/caption"].ShouldBe("Too long");
        request.ToJson().ShouldContain("\"readOnly\":false");
        NodeEditorRequest.Parse("{\"token\":\"\"}").ShouldBeNull();
        NodeEditorRequest.Parse("not json").ShouldBeNull();
    }

    // ───────────── rich text the caller may not change (E1b) ─────────────

    [Theory]
    [InlineData(false, false)] // rich text is all there is: nothing to apply
    [InlineData(true, true)]   // the title is still the caller's to change
    public void ThePanelOffersApplyOnlyWhenSomethingElseMayChange(bool withTitle, bool apply)
    {
        _api.Served = RichField(withTitle);
        // As the studio sends it (ContentDesigner's ValueEditorRequest, camelCase).
        var json = """{"token":"t1","field":"block.image","version":2,"content":{"text":"<p>Hello</p>"},"readOnly":false,"richTextReadOnly":true,"richTextReason":"Not yours"}""";

        var cut = Panel(NodeEditorRequest.Parse(json).ShouldNotBeNull());

        cut.Find("textarea").HasAttribute("readonly").ShouldBeTrue();
        cut.Find(".df-readonly-rich").TextContent.ShouldBe("Not yours");
        cut.FindAll(".df-node-editor__actions").Count.ShouldBe(apply ? 1 : 0);
    }

    private static FieldSnapshot RichField(bool withTitle)
    {
        var field = Field();
        field.FormModes = [];
        field.DefaultFormMode = null;
        var text = new FieldProperty { Key = "text", Label = "Text", Kind = PropertyKind.RichText };
        field.Properties = withTitle ? [new FieldProperty { Key = "title", Label = "Title", Kind = PropertyKind.Text }, text] : [text];
        return field;
    }

    private static ContentEditorState RichState(bool withTitle)
    {
        var field = RichField(withTitle);
        return new ContentEditorState(field, JsonSerializer.SerializeToElement(new { text = "<p>Hello</p>" }), null);
    }

    [Fact]
    public void RichTextTheCallerMayNotChangeIsReadOnlyWithTheReason()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, RichState(withTitle: true))
            .Add(x => x.RichTextReadOnly, true).Add(x => x.RichTextReason, "Not yours to format"));
        var rich = cut.FindComponent<MudTailRichText>().Instance;
        rich.Level.ShouldBe("none");
        rich.Value.ShouldBe("<p>Hello</p>");
        rich.AriaLabel.ShouldBe("Text");
        cut.Find(".df-readonly-rich").TextContent.ShouldBe("Not yours to format");
        cut.Find("input").HasAttribute("readonly").ShouldBeFalse(); // the other values stay editable
        cut.Find("fieldset.df-form-set").HasAttribute("disabled").ShouldBeFalse();
    }

    [Fact]
    public void RichTextStaysEditableWithTheRight()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, RichState(withTitle: false)));
        cut.FindComponent<MudTailRichText>().Instance.Level.ShouldBe("full");
        cut.FindAll(".df-readonly-rich").ShouldBeEmpty();
    }

    [Fact]
    public void RichTextIsEditedInTheCallersLevelAndTheValueComesBack()
    {
        var state = RichState(withTitle: false);
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state).Add(x => x.RichTextLevel, "basic"));
        var rich = cut.FindComponent<MudTailRichText>();
        rich.Instance.Level.ShouldBe("basic");

        cut.InvokeAsync(() => rich.Instance.ValueChanged.InvokeAsync("<p>Hello <strong>you</strong></p>"));

        state.Content()["text"]!.GetValue<string>().ShouldBe("<p>Hello <strong>you</strong></p>");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ThereIsNothingToApplyOnlyWhenRichTextIsAll(bool withTitle, bool onlyRichText) =>
        RichState(withTitle).OnlyRichText.ShouldBe(onlyRichText);
}
