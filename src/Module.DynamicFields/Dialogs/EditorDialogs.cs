using soft.square.net.ModularBlazor.Abstractions;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The dialogs that can edit a field's content instead of the generic editor (a field's <c>editorDialog</c>, P30). A
/// module offers one by declaring <see cref="Capability"/> on its dialog
/// (<c>[ClientDialog("Module.Media/edit-image", Provides = new[] { "editor:content", "editor:read-only" })]</c>); the
/// field builder lists them with a picker, never a typed id. The contract such a dialog accepts is in
/// <c>docs/hosting-the-editor.md</c>.
/// </summary>
public static class EditorDialogs
{
    /// <summary>A dialog that edits one content node: takes <c>{ content, style, ... }</c>, closes with <c>{ content, style }</c>.</summary>
    public const string Capability = "editor:content";

    /// <summary>
    /// Declared next to <see cref="Capability"/> by a dialog that honours <c>readOnly</c> (shows the values, changes
    /// nothing, no Save). A dialog without it gets a disabled button in the Studio where the values may not be changed.
    /// </summary>
    public const string ReadOnlyCapability = "editor:read-only";

    /// <summary>DynamicFields' own generic editor: what a field without an editor dialog is edited with.</summary>
    public const string Generic = "Module.DynamicFields/edit-content";

    /// <summary>Where a dialog stands in the signed-in user's catalog.</summary>
    public enum Availability
    {
        /// <summary>Installed and offered as a content editor (it declares <see cref="Capability"/>).</summary>
        Available,

        /// <summary>Installed, but not offered as a content editor: it does not declare the capability, or the user lacks its permission.</summary>
        NotAnEditor,

        /// <summary>No module in the user's catalog provides it (uninstalled, renamed, or not granted).</summary>
        Unavailable
    }

    /// <summary>One choice of the builder's picker.</summary>
    /// <param name="Title">The dialog's own title (English), or null when the catalog doesn't offer it.</param>
    /// <param name="ReadOnly">Whether it declares <see cref="ReadOnlyCapability"/>.</param>
    public sealed record Option(string Id, string? Title, Availability Availability, bool ReadOnly);

    /// <summary>
    /// The dialogs to offer for a field: each one that declares <see cref="Capability"/>, in catalog order, except the
    /// generic editor (an empty choice means it). The field's own <paramref name="current"/> id is always kept: when the
    /// catalog doesn't offer it, it comes last, marked, so a stored value is shown and saved back, never dropped.
    /// </summary>
    public static IReadOnlyList<Option> Options(IModuleDialogs dialogs, string? current)
    {
        var options = new List<Option>();
        foreach (var d in dialogs.FindProviders(Capability))
        {
            if (string.Equals(d.Id, Generic, StringComparison.OrdinalIgnoreCase) || options.Any(o => o.Id == d.Id)) continue;
            options.Add(new Option(d.Id, d.Title, Availability.Available, d.HasCapability(ReadOnlyCapability)));
        }

        if (current?.Trim() is { Length: > 0 } id && !string.Equals(id, Generic, StringComparison.OrdinalIgnoreCase)
            && options.All(o => o.Id != id))
            options.Add(new Option(id, null, dialogs.IsAvailable(id) ? Availability.NotAnEditor : Availability.Unavailable, false));

        return options;
    }

    /// <summary>
    /// The dialog that edits a field's content: its own when the user's catalog has it, else the generic editor. A
    /// caller (the Content Designer, Content) passes it the run-time parameters of the contract, whichever it is.
    /// </summary>
    public static string Resolve(IModuleDialogs dialogs, string? editorDialog) =>
        editorDialog?.Trim() is { Length: > 0 } id && dialogs.IsAvailable(id) ? id : Generic;
}
