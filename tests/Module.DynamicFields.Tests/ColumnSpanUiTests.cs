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
        Options(Show(Title(), Parent("grid", new { columns = new { @base = "1", md = "4" } }))).ShouldBe(",1,2,3,4,full");
    }

    [Fact]
    public void A_grid_of_four_starts_with_one_column_on_narrow_pages()
    {
        var grid = Parent("grid", new { columns = "4", spacing = "md" });
        var page = Show(grid, Parent("stack"));
        page.FindAll("#np-t-columns-md").ShouldBeEmpty();

        page.Find("#np-t-columns-widths").Change(true);
        Tokens(grid).ShouldBe("""{"spacing":"md","columns":{"base":"1","md":"4"}}""");
        page.Find("#np-t-columns").GetAttribute("value").ShouldBe("1");
        page.Find("#np-t-columns-md").GetAttribute("value").ShouldBe("4");

        page.Find("#np-t-columns-sm option").TextContent.ShouldBe("(1)"); // what it has from the narrower width
        page.Find("#np-t-columns-xl option").TextContent.ShouldBe("(4)");

        page.Find("#np-t-columns-sm").Change("2");
        Tokens(grid).ShouldBe("""{"spacing":"md","columns":{"base":"1","sm":"2","md":"4"}}""");
        page.Find("#np-t-columns").Change("");
        page.Find("#np-t-columns-sm").Change("");
        Tokens(grid).ShouldBe("""{"spacing":"md","columns":{"md":"4"}}""");

        page.Find("#np-t-columns-widths").Change(false);
        Tokens(grid).ShouldBe("""{"spacing":"md","columns":"4"}""");
    }

    [Fact]
    public void A_span_by_page_width_offers_the_columns_of_each_width()
    {
        var node = Title(new { span = "3" });
        var page = Show(node, Parent("grid", new { columns = new { @base = "2", lg = "4" } }));
        page.Find("#np-t-span-widths").Change(true);
        Options(page).ShouldBe(",1,2,3,full"); // 3 is what it was: kept, though this width has 2
        string At(string width) => string.Join(",", page.FindAll($"#np-t-span-{width} option").Select(o => o.GetAttribute("value")));
        At("md").ShouldBe(",1,2,full");
        At("lg").ShouldBe(",1,2,3,4,full");

        page.Find("#np-t-span").Change("full");
        page.Find("#np-t-span-lg").Change("3");
        Tokens(node).ShouldBe("""{"span":{"base":"full","lg":"3"}}""");
    }

    [Fact]
    public void Nothing_left_by_page_width_removes_the_token()
    {
        var node = Title();
        DisplayEditor.SetByWidth(node, "span", true);
        Tokens(node).ShouldBe("""{"span":{"base":"1"}}""");
        DisplayEditor.SetTokenAt(node, "span", "base", null);
        node.Tokens.ShouldBeNull();
    }

    private static string Tokens(DisplayNode node) => node.Tokens!.Value.GetRawText();

    [Fact]
    public void Outside_a_grid_it_shows_only_to_be_removed()
    {
        Show(Title(), Parent("stack")).FindAll("#np-t-span").ShouldBeEmpty();
        Options(Show(Title(new { span = "3" }), Parent("stack"))).ShouldBe(",3");
    }
}
