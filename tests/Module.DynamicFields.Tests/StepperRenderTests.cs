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
/// DynamicFields v2 P3, rendered (bUnit, no browser): the editor's widgets and form modes, the form mode switcher, the
/// builder's Form modes and Find and filter steps, and the preview window. Checks what screen readers and the keyboard
/// get: labels, groups, pressed states, live notes, disabled controls with a reason.
/// </summary>
public sealed class StepperRenderTests : BunitContext
{
    private sealed class Catalog : IModuleDialogs
    {
        public Task<DialogResult> ShowAsync(string dialogId, object? parameters = null, DialogOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public bool IsAvailable(string dialogId) => dialogId == "Module.Storage/pick-files";
    }

    private sealed class Reference(object parameters) : IDialogReference
    {
        public string Id => "Module.DynamicFields/field-preview";
        public JsonElement? Parameters { get; } = JsonSerializer.SerializeToElement(parameters);
        public T? GetParameters<T>() => Parameters is { } p ? p.Deserialize<T>(new JsonSerializerOptions(JsonSerializerDefaults.Web)) : default;
        public void Close(object? data = null) { }
        public void Cancel() { }
    }

    private sealed class Remembered : IFormModePreferences
    {
        public Dictionary<string, string?> Kept { get; } = [];
        public ValueTask<string?> GetAsync(string fieldKey, CancellationToken cancellationToken = default) => ValueTask.FromResult(Kept.GetValueOrDefault(fieldKey));
        public Task<bool> SetAsync(string fieldKey, string? mode, CancellationToken cancellationToken = default)
        {
            Kept[fieldKey] = mode;
            return Task.FromResult(true);
        }
    }

    public StepperRenderTests()
    {
        Services.AddLocalization();
        Services.AddSingleton<IModuleDialogs, Catalog>();
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static FieldSnapshot Field() => new()
    {
        Key = "post.review",
        Version = 1,
        Title = "Review",
        SchemaType = "Review",
        Properties =
        [
            new FieldProperty { Key = "headline", Label = "Headline", Kind = PropertyKind.Text, Required = true, Widget = "textarea" },
            new FieldProperty { Key = "rating", Label = "Rating", Kind = PropertyKind.Integer, Minimum = 1, Maximum = 5, Widget = "slider" },
            new FieldProperty { Key = "verdict", Label = "Verdict", Kind = PropertyKind.Choice, Options = ["buy", "skip"], Widget = "radios" },
            new FieldProperty { Key = "tags", Label = "Tags", Kind = PropertyKind.Choice, Options = ["a", "b"], Multiple = true, Widget = "buttons" },
            new FieldProperty { Key = "spoiler", Label = "Spoiler", Kind = PropertyKind.Boolean, Widget = "switch" },
            new FieldProperty { Key = "image", Label = "Image", Kind = PropertyKind.Asset, Widget = "id" }
        ],
        Style = [],
        Children = [],
        FormModes = [new FormMode { Key = "quick", Label = "Quick edit", Description = "The verdict only", Values = [new FormModeValue { Key = "verdict", Widget = "buttons" }], Style = false }]
    };

    [Fact]
    public void TheWholeFormShowsEachValueWithItsWidget()
    {
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, new ContentEditorState(Field(), null, null)));

        cut.Find("textarea#" + cut.Find("label[for$='-headline']").GetAttribute("for")).ShouldNotBeNull();
        var slider = cut.Find("input[type=range]");
        slider.GetAttribute("min").ShouldBe("1");
        slider.GetAttribute("max").ShouldBe("5");
        cut.Find("output.df-slider-value").GetAttribute("for").ShouldBe(slider.Id);
        cut.Find("[role=radiogroup]").GetAttribute("aria-label").ShouldBe("Verdict");
        cut.FindAll("[role=radiogroup] input[type=radio]").Count.ShouldBe(3); // none, buy, skip
        cut.Find("[role=group][aria-label=Tags]").QuerySelectorAll("button[aria-pressed]").Length.ShouldBe(2);
        cut.Find("input[role=switch]").ShouldNotBeNull();
        cut.Markup.ShouldNotContain("Choose…"); // the image's widget is a typed id
    }

    [Fact]
    public void ButtonsAreToggledAndSayWhetherTheyArePressed()
    {
        var state = new ContentEditorState(Field(), null, null);
        var cut = Render<ContentEditorForm>(p => p.Add(x => x.State, state));

        cut.Find("[aria-label=Tags] button").Click();

        cut.Find("[aria-label=Tags] button").GetAttribute("aria-pressed").ShouldBe("true");
        state.Values.Single(v => v.Property.Key == "tags").Items.ShouldContain("a");
    }

    [Fact]
    public void AModeShowsItsValuesAndNamesTheRequiredOnesItLeavesOut()
    {
        string? asked = null;
        var cut = Render<ContentEditorForm>(p => p
            .Add(x => x.State, new ContentEditorState(Field(), null, null))
            .Add(x => x.Mode, "quick")
            .Add(x => x.ModeChanged, m => asked = m));

        cut.FindAll(".df-value").Count.ShouldBe(1);
        cut.Find("[aria-label=Verdict] button").ShouldNotBeNull(); // the mode's widget
        cut.Markup.ShouldNotContain("df-style");
        var note = cut.Find(".df-hidden-required");
        note.GetAttribute("role").ShouldBe("status");
        note.TextContent.ShouldContain("Headline");

        note.QuerySelector("button")!.Click();
        asked.ShouldBe(FormModeView.Full);
    }

    [Fact]
    public void TheSwitcherKeepsTheChoiceAndForgetsTheDefault()
    {
        var kept = new Remembered();
        var mode = FormModeView.Full;
        var cut = Render<FormModeSwitcher>(p => p
            .Add(x => x.Field, Field())
            .Add(x => x.Mode, mode)
            .Add(x => x.ModeChanged, m => mode = m)
            .Add(x => x.Preferences, kept));

        var select = cut.Find("select");
        cut.Find($"label[for='{select.Id}']").TextContent.ShouldBe("Form");
        select.Change("quick");
        mode.ShouldBe("quick");
        kept.Kept["post.review"].ShouldBe("quick");
        cut.Find($"#{select.Id}-hint").TextContent.ShouldBe("The verdict only");

        cut.Find("select").Change(FormModeView.Full);
        kept.Kept["post.review"].ShouldBeNull(); // the whole form is the default: nothing to keep
    }

    [Fact]
    public void NoSwitcherWithoutModes()
    {
        var field = Field();
        field.FormModes = null;
        Render<FormModeSwitcher>(p => p.Add(x => x.Field, field)).Markup.Trim().ShouldBeEmpty();
    }

    private static FieldBuilderState Builder()
    {
        var state = new FieldBuilderState { Key = "post.review", Title = "Review", SchemaType = "Review" };
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "headline", Label = "Headline", Required = true });
        state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "spoiler", Label = "Spoiler", Kind = PropertyKind.Boolean });
        return state;
    }

    [Fact]
    public void TheFormModesStepAddsAQuickEditWithTheRequiredValues()
    {
        var state = Builder();
        var cut = Render<FormModesStep>(p => p.Add(x => x.State, state));

        cut.FindAll("button").First(b => b.TextContent.Contains("quick edit")).Click();

        var mode = state.FormModes.ShouldHaveSingleItem();
        mode.Key.ShouldBe("quick");
        mode.Values.Select(v => v.Key).ShouldBe(["headline"]);
        cut.Find(".df-row-toggle").GetAttribute("aria-expanded").ShouldBe("true");
        cut.FindAll("input[type=radio][name=df-default-mode]").Count.ShouldBe(2);

        cut.FindAll("input[type=radio][name=df-default-mode]")[1].Change(true);
        state.DefaultFormMode.ShouldBe("quick");
    }

    [Fact]
    public void TheFindStepExplainsWhatCannotBeIndexedAndEnforcesTheCap()
    {
        var state = Builder();
        var cut = Render<FindFilterStep>(p => p.Add(x => x.State, state));

        cut.Markup.ShouldContain("Not indexable"); // the boolean
        cut.Find("table caption").ClassList.ShouldContain("mn-sr-only");
        cut.Find("[role=status]").TextContent.ShouldContain("0 of 20");

        cut.Find("tbody input[type=checkbox]").Change(true);
        state.Properties[0].Indexed.ShouldBeTrue();
        cut.Find("[role=status]").TextContent.ShouldContain("1 of 20");
        cut.Find("select").GetAttribute("aria-label")!.ShouldContain("Headline");

        for (var i = 0; i < FieldBuilderState.MaxIndexedValues; i++)
        {
            var row = new FieldBuilderState.PropertyRow { Key = $"v{i}", Label = $"V{i}" };
            if (i < FieldBuilderState.MaxIndexedValues - 1) row.SetIndexed(true);
            state.Properties.Add(row);
        }
        cut.Render();
        var last = cut.FindAll("tbody th input[type=checkbox]").Last();
        last.HasAttribute("disabled").ShouldBeTrue();
        last.GetAttribute("aria-describedby").ShouldBe("df-index-full");
        cut.Find("#df-index-full").ShouldNotBeNull();
    }

    [Fact]
    public void ThePreviewWindowFollowsTheDraft()
    {
        var session = FieldPreviewHub.Open();
        try
        {
            var cut = Render<FieldPreviewDialog>(p => p.AddCascadingValue<IDialogReference>(new Reference(new { session = session.Id })));
            cut.Markup.ShouldContain("Waiting for the draft");

            var state = Builder();
            session.Publish(state.ToSnapshot(), state.ToDraft());
            cut.WaitForAssertion(() => cut.FindAll(".df-value").Count.ShouldBe(2));

            state.Properties.Add(new FieldBuilderState.PropertyRow { Key = "summary", Label = "Summary" });
            session.Publish(state.ToSnapshot(), state.ToDraft());
            cut.WaitForAssertion(() => cut.FindAll(".df-value").Count.ShouldBe(3));

            cut.FindAll("button").First(b => b.TextContent.Contains("Check required")).Click();
            cut.Find(".mn-row-actions [role=status]").TextContent.ShouldContain("1 required value(s) missing");

            FieldPreviewHub.Close(session);
            cut.WaitForAssertion(() => cut.Markup.ShouldContain("is closed"));
        }
        finally
        {
            FieldPreviewHub.Close(session);
        }
    }
}
