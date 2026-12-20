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

/// <summary>A value's width: the editor form puts narrow values on one row, and the builder keeps what was set.</summary>
public sealed class ValueWidthUiTests : BunitContext
{
    public ValueWidthUiTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
        Services.AddSingleton(Substitute.For<IHttpClientFactory>());
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<ContentEditorForm> Form(params FieldProperty[] properties)
    {
        var field = new FieldSnapshot
        {
            Key = "block.event", Version = 1, Title = "Event", SchemaType = "CreativeWork", Properties = [.. properties], Style = [], Children = []
        };
        var state = new ContentEditorState(field, JsonSerializer.SerializeToElement(new { }), null);
        return Render<ContentEditorForm>(p => p.Add(x => x.State, state));
    }

    private static FieldProperty Text(string key, int? width = null) => new() { Key = key, Label = key, Kind = PropertyKind.Text, Width = width };

    [Fact]
    public void NarrowValuesShareARow()
    {
        var cut = Form(Text("headline"), Text("author", 6), Text("desk", 3));

        cut.Find(".df-arranged").Children.Length.ShouldBe(3);
        var sized = cut.FindAll(".df-value--sized");
        sized.Select(e => e.GetAttribute("style")).ShouldBe(["--df-span:6", "--df-span:3"]);
        sized[0].ClassList.ShouldNotContain("df-value--narrow");
        sized[1].ClassList.ShouldContain("df-value--narrow");
    }

    [Fact]
    public void WithoutWidthsTheFormIsUnchanged()
    {
        var cut = Form(Text("headline"), Text("author"));

        cut.FindAll(".df-arranged").ShouldBeEmpty();
        cut.FindAll(".df-value--sized").ShouldBeEmpty();
    }

    [Fact]
    public void TheBuilderKeepsAValuesWidth()
    {
        var state = FieldBuilderState.From("block.event", new FieldDraft
        {
            Title = "Event", SchemaType = "CreativeWork", Properties = [Text("author", 6), Text("headline")], Style = [], Children = []
        });

        state.ToDraft().Properties.Select(p => p.Width).ShouldBe([6, null]);
    }
}
