using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Logic;

/// <summary>
/// A field's value rules (<see cref="ValueRules"/>) applied to the content that is rendered: a value its condition hides
/// is not there, and a calculated value is computed from the others, whatever was stored for it. The renderer, the page
/// head and the page's JSON-LD apply them first, so every host shows the same.
/// </summary>
public static class RenderLogic
{
    /// <summary>A field's values as <see cref="ValueLogic"/> reads them.</summary>
    public static IReadOnlyList<LogicValue> ValuesOf(RenderField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return [.. field.Properties.Select(p => new LogicValue(p.Key, p.Label, p.Kind.ToString(), p.Multiple, p.Required, p.Rules))];
    }

    /// <summary>
    /// The content with its own and its children's rules applied, each by its own field. The same instance when nothing
    /// changes, so a tree without rules costs a walk and no copy; applying it twice is the same as once.
    /// </summary>
    public static RenderContent Apply(RenderContent root, IRenderCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(catalog);
        return Apply(root, catalog, depth: 1);
    }

    private static RenderContent Apply(RenderContent node, IRenderCatalog catalog, int depth)
    {
        if (depth > 32) return node; // far below any tree that renders
        var content = node.Content;
        if (catalog.Field(node.Field, node.FieldVersion) is { } field && field.Properties.Any(p => p.Rules is not null))
        {
            var values = ValuesOf(field);
            if (ValueLogic.HasRules(values))
            {
                var applied = ValueLogic.Evaluate(values, content).Apply(content);
                if (!Same(applied, content)) content = applied;
            }
        }

        List<RenderContent>? children = null;
        if (node.Children is { Count: > 0 } sent)
            for (var i = 0; i < sent.Count; i++)
            {
                if (sent[i] is not { } child) continue;
                var applied = Apply(child, catalog, depth + 1);
                if (ReferenceEquals(applied, child)) continue;
                children ??= [.. sent];
                children[i] = applied;
            }

        if (children is null && Same(content, node.Content)) return node;
        return node with { Content = content, Children = children ?? node.Children };
    }

    private static bool Same(JsonElement a, JsonElement b) =>
        a.ValueKind == b.ValueKind && (a.ValueKind == JsonValueKind.Undefined || string.Equals(a.GetRawText(), b.GetRawText(), StringComparison.Ordinal));
}
