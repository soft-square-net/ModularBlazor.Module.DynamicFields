using soft.square.net.DynamicFields.Rendering;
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

    /// <summary>
    /// A single image file edited with its texts (alternative text, description, keywords) in the image dialog; the
    /// default for a value that takes images only and has a description or keywords of its own.
    /// </summary>
    public const string Image = "image";

    public const int MaxFormModes = 10;
    public const int KeyMaxLength = 32;

    /// <summary>The widgets of a kind, the default first; empty when the kind has one fixed control (as Core's FormModes.WidgetsFor).</summary>
    public static IReadOnlyList<string> WidgetsFor(PropertyKind kind, bool multiple) => kind switch
    {
        PropertyKind.Text => multiple ? [] : ["input", "textarea"],
        PropertyKind.Integer or PropertyKind.Decimal => multiple ? [] : ["input", "slider"],
        PropertyKind.Boolean => multiple ? [] : ["checkbox", "switch", "radios"],
        PropertyKind.Choice => multiple ? ["checkboxes", "buttons"] : ["select", "radios", "buttons"],
        PropertyKind.Asset => multiple ? ["picker", "id"] : ["picker", "id", Player, Image],
        PropertyKind.Keyword or PropertyKind.Term => ["picker", "id"],
        _ => []
    };

    /// <summary>Whether a widget fits a value: its kind has it, and a slider has both limits.</summary>
    public static bool Fits(string? widget, PropertyKind kind, bool multiple, double? minimum, double? maximum) =>
        widget is not null && WidgetsFor(kind, multiple).Contains(widget) && (widget != "slider" || (minimum is not null && maximum is not null));

    /// <summary>
    /// The widget a value shows with: the mode's when it fits, else the value's own, else the kind's default. The image
    /// widget is the default of an images-only value with a description or keywords of its own, which only the field's
    /// <paramref name="schemaType"/> and <paramref name="values"/> can tell.
    /// </summary>
    public static string? WidgetOf(FieldProperty property, string? modeWidget = null, string? schemaType = null,
        IEnumerable<FieldProperty>? values = null)
    {
        var multiple = property.Multiple == true;
        if (Fits(modeWidget, property.Kind, multiple, property.Minimum, property.Maximum)) return modeWidget;
        if (Fits(property.Widget, property.Kind, multiple, property.Minimum, property.Maximum)) return property.Widget;
        var widgets = WidgetsFor(property.Kind, multiple);
        if (widgets.Contains(Player) && TakesVideosOnly(property.Accept)) return Player;
        if (widgets.Contains(Image) && values is not null && TakesImagesOnly(property.Accept)
            && ImageTextsOf(schemaType, values, property.Key).HasOwn) return Image;
        return widgets.Count > 0 ? widgets[0] : null;
    }

    /// <summary>The values that are an image value's alternative text, description and keywords (the rendering library's rule).</summary>
    public static ImageTexts.Keys ImageTextsOf(string? schemaType, IEnumerable<FieldProperty> values, string assetKey) => ImageTexts.Of(schemaType ?? "",
        [.. values.Select(p => new ImageTextProperty(p.Key, p.Kind == PropertyKind.Asset, p.Multiple == true,
            p.Kind is PropertyKind.Text or PropertyKind.RichText, p.Kind == PropertyKind.Keyword, p.SchemaProperty))], assetKey);

    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".svg", ".bmp", ".tif", ".tiff", ".heic"];

    /// <summary>Whether an accept entry names images (as Core's ImageValues.IsImageType).</summary>
    public static bool IsImageType(string entry) => entry.Trim() is var type
        && (type.StartsWith("image/", StringComparison.OrdinalIgnoreCase) || ImageExtensions.Contains(type, StringComparer.OrdinalIgnoreCase));

    /// <summary>Whether a file value accepts images and nothing else.</summary>
    public static bool TakesImagesOnly(IEnumerable<string>? accept) => accept?.ToList() is { Count: > 0 } list && list.All(IsImageType);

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
        "image" => "Image with alt, description and keywords",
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

        /// <summary>
        /// The texts shown with their image rather than on their own rows: a text's key → its image value's key (an image
        /// value with the image widget).
        /// </summary>
        public IReadOnlyDictionary<string, string> WithImage { get; init; } = new Dictionary<string, string>();

        public bool Shows(string valueKey) => Items.Any(i => i.Property.Key == valueKey) || WithImage.ContainsKey(valueKey);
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
            ? [.. field.Properties.Select(p => new Item(p, WidgetOf(p, null, field.SchemaType, field.Properties)))]
            : [.. definition.Values.Where(v => byKey.ContainsKey(v.Key))
                .Select(v => new Item(byKey[v.Key], WidgetOf(byKey[v.Key], v.Widget, field.SchemaType, field.Properties)))];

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

        // The texts of an image shown with the image widget are edited with it, wherever the mode or group put them.
        var withImage = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var image in sections.SelectMany(s => s.Items).Where(i => i.Widget == Image))
        {
            var texts = ImageTextsOf(field.SchemaType, field.Properties, image.Property.Key);
            foreach (var key in new[] { texts.Alt, texts.Description, texts.Keywords }.OfType<string>())
                withImage.TryAdd(key, image.Property.Key);
        }
        if (withImage.Count > 0)
            sections = [.. sections.Select(s => s with { Items = [.. s.Items.Where(i => !withImage.ContainsKey(i.Property.Key))] })
                .Where(s => s.Items.Count > 0)];

        var shown = sections.SelectMany(s => s.Items).Select(i => i.Property.Key).Concat(withImage.Keys).ToHashSet(StringComparer.Ordinal);
        var inScope = field.Properties.Where(p => group is null || groups is null || (p.Group ?? groups[0].Key) == group);
        var hidden = inScope.Where(p => !shown.Contains(p.Key)).ToList();
        var style = group is null && (definition?.Style != false);
        return new Layout(definition?.Key ?? Full, sections, style, hidden) { WithImage = withImage };
    }
}
