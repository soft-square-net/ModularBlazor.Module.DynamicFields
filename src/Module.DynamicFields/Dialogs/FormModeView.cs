using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The client's copy of the widgets per kind and of the form mode rules (Core's <c>FormModes</c>), and what an editor
/// shows in one form mode: the sections (a root field's groups) in the mode's order, the values in each in the mode's
/// order with the widget each shows with, whether the style shows, and the required values the mode leaves out.
/// </summary>
public static class FormModeView
{
    /// <summary>The whole form, which every field has: every value in the field's order, with its own widget, and the style.</summary>
    public const string Full = "full";

    /// <summary>A single video file in the video player; the default for a value that takes videos only.</summary>
    public const string Player = "player";

    public const int MaxFormModes = 10;
    public const int KeyMaxLength = 32;

    /// <summary>The widgets of a kind, the default first; empty when the kind has one fixed control (as Core's FormModes.WidgetsFor).</summary>
    public static IReadOnlyList<string> WidgetsFor(PropertyKind kind, bool multiple) => kind switch
    {
        PropertyKind.Text => multiple ? [] : ["input", "textarea"],
        PropertyKind.Integer or PropertyKind.Decimal => multiple ? [] : ["input", "slider"],
        PropertyKind.Boolean => multiple ? [] : ["checkbox", "switch", "radios"],
        PropertyKind.Choice => multiple ? ["checkboxes", "buttons"] : ["select", "radios", "buttons"],
        PropertyKind.Asset => multiple ? ["picker", "id"] : ["picker", "id", Player],
        PropertyKind.Keyword or PropertyKind.Term => ["picker", "id"],
        _ => []
    };

    /// <summary>Whether a widget fits a value: its kind has it, and a slider has both limits.</summary>
    public static bool Fits(string? widget, PropertyKind kind, bool multiple, double? minimum, double? maximum) =>
        widget is not null && WidgetsFor(kind, multiple).Contains(widget) && (widget != "slider" || (minimum is not null && maximum is not null));

    /// <summary>The widget a value shows with: the mode's when it fits, else the value's own, else the kind's default.</summary>
    public static string? WidgetOf(FieldProperty property, string? modeWidget = null)
    {
        var multiple = property.Multiple == true;
        if (Fits(modeWidget, property.Kind, multiple, property.Minimum, property.Maximum)) return modeWidget;
        if (Fits(property.Widget, property.Kind, multiple, property.Minimum, property.Maximum)) return property.Widget;
        var widgets = WidgetsFor(property.Kind, multiple);
        if (widgets.Contains(Player) && TakesVideosOnly(property.Accept)) return Player;
        return widgets.Count > 0 ? widgets[0] : null;
    }

    private static bool TakesVideosOnly(IEnumerable<string>? accept) =>
        accept?.ToList() is { Count: > 0 } list && list.All(a => a.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
            || a.Trim().ToLowerInvariant() is ".mp4" or ".webm" or ".ogv" or ".m3u8" or ".mpd" or ".mov");

    /// <summary>The English name of a widget (a key of the module's texts).</summary>
    public static string WidgetLabel(string widget) => widget switch
    {
        "input" => "One line",
        "textarea" => "Text area",
        "slider" => "Slider",
        "checkbox" => "Checkbox",
        "switch" => "Switch",
        "radios" => "Radio buttons",
        "select" => "Drop-down list",
        "buttons" => "Buttons",
        "checkboxes" => "Checkboxes",
        "picker" => "Picker dialog",
        "player" => "Video player",
        "id" => "Typed id",
        _ => widget
    };

    /// <summary>
    /// The mode an editor opens with: the user's own choice when the field still has it, else the field's default, else
    /// the whole form.
    /// </summary>
    public static string Resolve(FieldSnapshot field, string? chosen)
    {
        bool Has(string? key) => key == Full || (key is not null && field.FormModes?.Any(m => m.Key == key) == true);
        if (Has(chosen)) return chosen!;
        if (Has(field.DefaultFormMode)) return field.DefaultFormMode!;
        return Full;
    }

    /// <summary>
    /// As <see cref="Resolve(FieldSnapshot, string?)"/>, for an editor opened on one value (<paramref name="focus"/>, a
    /// value key): when the mode does not show that value, the whole form, so the value asked for is always there. An
    /// unknown value key changes nothing.
    /// </summary>
    public static string Resolve(FieldSnapshot field, string? chosen, string? focus, string? group = null)
    {
        var mode = Resolve(field, chosen);
        if (string.IsNullOrWhiteSpace(focus) || field.Properties.All(p => p.Key != focus)) return mode;
        return For(field, mode, group).Shows(focus) ? mode : Full;
    }

    /// <summary>One value as a mode shows it.</summary>
    public sealed record Item(FieldProperty Property, string? Widget);

    /// <summary>A section of the form: a root field's group (null: the field has none), and its values.</summary>
    public sealed record Section(PropertyGroup? Group, IReadOnlyList<Item> Items);

    /// <summary>What an editor shows in a mode.</summary>
    public sealed record Layout(string Mode, IReadOnlyList<Section> Sections, bool Style, IReadOnlyList<FieldProperty> Hidden)
    {
        /// <summary>The values the mode shows, in order.</summary>
        public IEnumerable<Item> Items => Sections.SelectMany(s => s.Items);

        public bool Shows(string valueKey) => Items.Any(i => i.Property.Key == valueKey);
    }

    /// <summary>
    /// The layout of <paramref name="mode"/> (unknown: the whole form). <paramref name="group"/> narrows it to one group
    /// without the style, as an SEO section asks (null: every group the mode shows).
    /// </summary>
    public static Layout For(FieldSnapshot field, string? mode, string? group = null)
    {
        var groups = field.Groups is { Count: > 0 } g ? g : null;
        var definition = mode == Full ? null : field.FormModes?.FirstOrDefault(m => m.Key == mode);
        var byKey = field.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);

        List<Item> items = definition is null
            ? [.. field.Properties.Select(p => new Item(p, WidgetOf(p)))]
            : [.. definition.Values.Where(v => byKey.ContainsKey(v.Key)).Select(v => new Item(byKey[v.Key], WidgetOf(byKey[v.Key], v.Widget)))];

        var sections = new List<Section>();
        if (groups is null) sections.Add(new Section(null, items));
        else
        {
            var order = definition?.Groups is { Count: > 0 } chosen
                ? chosen.Select(k => groups.FirstOrDefault(x => x.Key == k)).OfType<PropertyGroup>().ToList()
                : [.. groups];
            foreach (var section in order)
            {
                if (group is not null && section.Key != group) continue;
                var inGroup = items.Where(i => (i.Property.Group ?? groups[0].Key) == section.Key).ToList();
                if (inGroup.Count > 0) sections.Add(new Section(group is null ? section : null, inGroup));
            }
        }

        var shown = sections.SelectMany(s => s.Items).Select(i => i.Property.Key).ToHashSet(StringComparer.Ordinal);
        var inScope = field.Properties.Where(p => group is null || groups is null || (p.Group ?? groups[0].Key) == group);
        var hidden = inScope.Where(p => !shown.Contains(p.Key)).ToList();
        var style = group is null && (definition?.Style != false);
        return new Layout(definition?.Key ?? Full, sections, style, hidden);
    }
}
