namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>A node's <c>aspect</c> style as an editor's preview applies it.</summary>
public static class AssetAspect
{
    public const string Style = "aspect";

    /// <summary>The CSS ratio of an aspect token (<c>16-9</c> → <c>16 / 9</c>); null for <c>auto</c>, none and anything else.</summary>
    public static string? Css(string? token) =>
        token?.Split('-') is [var width, var height] && int.TryParse(width, out var w) && int.TryParse(height, out var h) && w > 0 && h > 0
            ? $"{w} / {h}"
            : null;

    /// <summary>The node's aspect style; null when the field has none.</summary>
    public static ContentEditorState.StyleState? Of(ContentEditorState state) => state.Styles.FirstOrDefault(s => s.Property.Key == Style);
}
