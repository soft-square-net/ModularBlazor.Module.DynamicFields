using Microsoft.AspNetCore.Components;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.Share.All;

// The display designer's panes (the dock-panel contract, as ContentDesigner's studio declares its own): each is the same
// DisplayPane component, which shows the part of the Displays tab its id names. Other modules can add panes to the studio.
[assembly: DockPanel("displays", "Displays", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "left", Icon = "layout-grid", Order = 10)]
[assembly: DockPanel("outline", "Outline", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "left", Icon = "list-tree", Order = 20)]
[assembly: DockPanel("preview", "Preview", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Document = true, Icon = "layout-template", Order = 30)]
[assembly: DockPanel("properties", "Properties", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "right", Icon = "sliders-horizontal", Order = 40)]
[assembly: DockPanel("details", "Details", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "right", Icon = "library", Order = 50)]
[assembly: DockPanel("toolbox", "Toolbox", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "right", Icon = "shapes", Order = 60)]
[assembly: DockPanel("problems", "Problems", typeof(DisplayPane), ForStudio = DisplayDock.Studio, Area = "bottom", Icon = "circle-alert", Order = 70)]

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>
/// What links the dock's panes to the open Displays tab. MudDock mounts each pane as a root component of its own, so the
/// tab gives them what to show (<see cref="Source"/>) and says when it changed. One tab is open at a time.
/// </summary>
public static class DisplayDock
{
    /// <summary>The studio key the panes are declared for.</summary>
    public const string Studio = "dynamicfields.display";

    /// <summary>The host's JS root component that renders a contributed panel.</summary>
    public const string RootComponent = "mb-module-panel";

    public static Func<string, RenderFragment>? Source { get; set; }

    /// <summary>The preview pane drew: the tab keeps its design canvas in step.</summary>
    public static Func<Task>? Rendered { get; set; }

    public static event Action? Changed;

    public static void Refresh() => Changed?.Invoke();

    /// <summary>
    /// The first arrangement: Displays over Outline at the start, the preview in the middle over Problems, Properties
    /// and Details at the end, the Toolbox auto-hidden on the end strip.
    /// </summary>
    public static object DefaultLayout(IReadOnlyList<ShellContribution> panels)
    {
        ShellContribution[] Of(params string[] ids) =>
            ids.Select(id => panels.FirstOrDefault(p => p.Id.EndsWith(":" + id, StringComparison.Ordinal))).OfType<ShellContribution>().ToArray();
        object Group(IEnumerable<ShellContribution> items, double weight) =>
            new { type = "group", weight, panels = items.Select(p => new { key = p.Id, title = p.LocalTitle }).ToList() };
        object Column(double weight, params (ShellContribution[] Items, double Weight)[] groups) =>
            new { type = "split", direction = "column", weight, children = groups.Where(g => g.Items.Length > 0).Select(g => Group(g.Items, g.Weight)).ToList() };

        var toolbox = Of("toolbox");
        // A pane another module adds goes beside Properties.
        var others = panels.Except(Of("displays", "outline", "preview", "problems", "properties", "details", "toolbox"));
        return new
        {
            version = 1,
            root = new
            {
                type = "split",
                direction = "row",
                weight = 1,
                children = new[]
                {
                    Column(1.3, (Of("displays"), 1.5), (Of("outline"), 1.5)),
                    Column(2.4, (Of("preview"), 3.5), (Of("problems"), 1)),
                    Group([.. Of("properties", "details"), .. others], 1.3)
                }
            },
            left = Array.Empty<object>(),
            right = toolbox.Length == 0 ? Array.Empty<object>() : [Group(toolbox, 1)]
        };
    }
}
