namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// A named editor layout of a field (DynamicFields v2 P3, Drupal's "form modes"): which of the field's values an editor
/// shows, in which order, with which widget, under which of a root field's groups, and whether the style section shows.
/// The whole form, every value in the field's order with its own widget, is always there as <see cref="FormModes.Full"/>
/// and is never listed. Form modes change only what the editor shows: content keeps every value, and the server checks
/// all of them whatever mode was used (a value a mode leaves out keeps what it had).
/// </summary>
/// <param name="Key">The mode's key, lowercase words joined by '-': <c>quick</c>, <c>studio-panel</c>; never <c>full</c>.</param>
/// <param name="Label">What the editor's mode switcher shows: "Quick edit".</param>
/// <param name="Values">The values shown, in this order, each with its widget in this mode (null: the value's own).</param>
/// <param name="Groups">
/// A root field's groups shown, in this order (null: every group, in the field's order). A value shows under its own group,
/// so each listed value's group must be listed.
/// </param>
/// <param name="Style">Whether the style section shows in this mode.</param>
/// <param name="Description">When to use the mode; the switcher shows it as a hint.</param>
public sealed record FormMode(
    string Key,
    string Label,
    IReadOnlyList<FormModeValue> Values,
    IReadOnlyList<string>? Groups = null,
    bool Style = true,
    string? Description = null);

/// <summary>One value of a <see cref="FormMode"/>: its key, and the widget it shows with in that mode (null: its own).</summary>
public sealed record FormModeValue(string Key, string? Widget = null);

/// <summary>
/// The widgets a value can be edited with, per kind (<see cref="FieldProperty.Widget"/>, <see cref="FormModeValue.Widget"/>),
/// and the reserved form mode <see cref="Full"/>. The first widget of a kind is its default; a kind with none offers no
/// choice (its control is fixed: a lookup's control comes from its binding, a person from the user picker).
/// </summary>
public static class FormModes
{
    /// <summary>The whole form: every value, in the field's order, with its own widget, and the style.</summary>
    public const string Full = "full";

    public const int MaxFormModes = 10;
    public const int KeyMaxLength = 32;

    // Widget names, as stored. The client renders each one (ContentEditorForm).
    public const string Input = "input";
    public const string Textarea = "textarea";
    public const string Slider = "slider";
    public const string Checkbox = "checkbox";
    public const string Switch = "switch";
    public const string Radios = "radios";
    public const string Select = "select";
    public const string Buttons = "buttons";
    public const string Checkboxes = "checkboxes";
    public const string Picker = "picker";
    public const string Id = "id";

    /// <summary>A single video file in MudTail's player, with its ad breaks; the default for a value that takes videos only.</summary>
    public const string Player = "player";

    /// <summary>
    /// A single image file edited with its texts (alternative text, description, keywords: <see cref="ImageValues"/>) in
    /// the image dialog; the default for a value that takes images only and has a description or keywords of its own.
    /// </summary>
    public const string Image = "image";

    /// <summary>The widgets of a kind, the default first; empty when the kind has one fixed control.</summary>
    public static IReadOnlyList<string> WidgetsFor(PropertyKind kind, bool multiple) => kind switch
    {
        PropertyKind.Text => multiple ? [] : [Input, Textarea],
        PropertyKind.Integer or PropertyKind.Decimal => multiple ? [] : [Input, Slider],
        PropertyKind.Boolean => multiple ? [] : [Checkbox, Switch, Radios],
        PropertyKind.Choice => multiple ? [Checkboxes, Buttons] : [Select, Radios, Buttons],
        PropertyKind.Asset => multiple ? [Picker, Id] : [Picker, Id, Player, Image],
        PropertyKind.Keyword or PropertyKind.Term => [Picker, Id],
        _ => []
    };

    /// <summary>
    /// The widget a value shows with: the mode's, else its own, else its kind's default (null: the fixed control). The
    /// image widget is the default of an images-only value with a description or keywords of its own, which only the
    /// field's <paramref name="schemaType"/> and <paramref name="values"/> can tell.
    /// </summary>
    public static string? WidgetOf(FieldProperty property, string? modeWidget = null, string? schemaType = null,
        IReadOnlyList<FieldProperty>? values = null)
    {
        var widgets = WidgetsFor(property.Kind, property.Multiple);
        if (modeWidget is not null && widgets.Contains(modeWidget)) return modeWidget;
        if (property.Widget is not null && widgets.Contains(property.Widget)) return property.Widget;
        if (widgets.Contains(Player) && TakesVideosOnly(property.Accept)) return Player;
        if (widgets.Contains(Image) && values is not null && ImageValues.TakesImagesOnly(property.Accept)
            && ImageValues.Of(schemaType ?? "", values, property.Key).HasOwn) return Image;
        return widgets.Count > 0 ? widgets[0] : null;
    }

    private static bool TakesVideosOnly(IReadOnlyList<string>? accept) =>
        accept is { Count: > 0 } && accept.All(a => a.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
            || a.Trim().ToLowerInvariant() is ".mp4" or ".webm" or ".ogv" or ".m3u8" or ".mpd" or ".mov");

    /// <summary>
    /// The mode an editor opens with: the one asked for (the user's own choice) when the field still has it, else the
    /// field's default, else <see cref="Full"/>.
    /// </summary>
    public static string Resolve(IReadOnlyList<FormMode>? modes, string? defaultMode, string? asked)
    {
        bool Has(string? key) => key == Full || (key is not null && modes?.Any(m => m.Key == key) == true);
        if (Has(asked)) return asked!;
        if (Has(defaultMode)) return defaultMode!;
        return Full;
    }
}
