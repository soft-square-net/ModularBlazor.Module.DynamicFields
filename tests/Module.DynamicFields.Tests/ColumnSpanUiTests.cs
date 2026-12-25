using System.Text.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>The Column span row of a display node's properties.</summary>
public sealed class ColumnSpanUiTests : BunitContext
{
    public ColumnSpanUiTests()
    {
        Services.AddLocalization();
        Services.AddSingleton(Substitute.For<IModuleDialogs>());
    }

    private static readonly RM.RenderField Field = new("post.x", 1, "X", "Article", [new RM.RenderProperty("headline", "Headline", RM.PropertyKind.Text)]);

    private static DisplayNode Title(object? tokens = null) =>
        new() { Kind = "value", Id = "t", Property = "headline", As = "heading", Tokens = tokens is null ? null : JsonSerializer.SerializeToElement(tokens) };

    private static DisplayNode Parent(string kind, object? tokens = null) =>
        new() { Kind = kind, Id = "p", Tokens = tokens is null ? null : JsonSerializer.SerializeToElement(tokens) };

    private IRenderedComponent<NodeProperties> Show(DisplayNode node, DisplayNode parent) =>
        Render<NodeProperties>(p => p.Add(c => c.Node, node).Add(c => c.Field, Field).Add(c => c.Parent, parent));

    private static string Options(IRenderedComponent<NodeProperties> page) =>
        string.Join(",", page.FindAll("#np-t-span option").Select(o => o.GetAttribute("value")));

    [Fact]
    public void In_a_grid_of_four_a_title_takes_three()
    {
        var node = Title();
        var page = Show(node, Parent("grid", new { columns = "4" }));
        Options(page).ShouldBe(",1,2,3,4,full");

        page.Find("#np-t-span").Change("3");
        DisplayEditor.Token(node, "span").ShouldBe("3");

        page.Find("#np-t-span").Change("");
        node.Tokens.ShouldBeNull();
    }

    [Fact]
    public void It_offers_what_the_grid_has()
    {
        Options(Show(Title(), Parent("grid"))).ShouldBe(",1,full");
        Options(Show(Title(new { span = "5" }), Parent("grid", new { columns = "2" }))).ShouldBe(",1,2,5,full");
        Options(Show(Title(), Parent("grid", new { columns = new { @base = "1", md = "4" } }))).ShouldBe(",1,2,3,4,5,6,7,8,9,10,11,12,full");
    }

    [Fact]
    public void Outside_a_grid_it_shows_only_to_be_removed()
    {
        Show(Title(), Parent("stack")).FindAll("#np-t-span").ShouldBeEmpty();
        Options(Show(Title(new { span = "3" }), Parent("stack"))).ShouldBe(",3");
    }
}
