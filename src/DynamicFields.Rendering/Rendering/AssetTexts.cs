using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>The texts that go with a file (MD2): Media keeps one of each per language; a content may override them.</summary>
public enum AssetText
{
    Alt,
    Caption,
    Credit
}

/// <summary>A value of a field as <see cref="AssetTexts"/> sees it: its key, whether it is a file, a list, a text, and its schema.org property.</summary>
public sealed record AssetTextProperty(string Key, bool IsAsset, bool Multiple, bool IsText, string? SchemaProperty);

/// <summary>
/// The values of a content that are a file's alternative text, caption and credit (MD2: "a block's caption/alt/credit
/// value overrides; an empty value inherits from Media"). For a file value <c>image</c>:
/// <list type="bullet">
/// <item>alt: <c>imageAlt</c>, else <c>alt</c>, else (an ImageObject) the value published as schema.org <c>description</c>,
/// the same rule as <see cref="ImageAlt"/>;</item>
/// <item>caption: <c>imageCaption</c>, else, when the field has only this one file value, <c>caption</c> or the value
/// published as schema.org <c>caption</c>;</item>
/// <item>credit: <c>imageCredit</c>, else, with one file value, <c>credit</c> or the value published as <c>creditText</c>.</item>
/// </list>
/// Only a single text value can be a slot, and a list of files has none (each file would need its own).
/// </summary>
public static class AssetTexts
{
    /// <summary>The slots of one file value: text → the key of the value that overrides it.</summary>
    public static IReadOnlyDictionary<AssetText, string> SlotsOf(string schemaType, IReadOnlyList<AssetTextProperty> properties, string assetKey)
    {
        var slots = new Dictionary<AssetText, string>();
        var asset = properties.FirstOrDefault(p => p.Key == assetKey);
        if (asset is not { IsAsset: true, Multiple: false }) return slots;
        var single = properties.Count(p => p.IsAsset) == 1;
        AssetTextProperty? Text(string? key) =>
            key is null ? null : properties.FirstOrDefault(p => p.Key == key && p.IsText && !p.Multiple && p.Key != assetKey);
        AssetTextProperty? Schema(string name) => properties.FirstOrDefault(p => p.SchemaProperty == name && p.IsText && !p.Multiple && p.Key != assetKey);

        var alt = Text(assetKey + "Alt") ?? Text("alt")
            ?? (schemaType.EndsWith("ImageObject", StringComparison.Ordinal) ? Schema("description") : null);
        var caption = Text(assetKey + "Caption") ?? (single ? Text("caption") ?? Schema("caption") : null);
        var credit = Text(assetKey + "Credit") ?? (single ? Text("credit") ?? Schema("creditText") : null);
        if (alt is not null) slots[AssetText.Alt] = alt.Key;
        if (caption is not null && caption.Key != alt?.Key) slots[AssetText.Caption] = caption.Key;
        if (credit is not null && credit.Key != alt?.Key && credit.Key != caption?.Key) slots[AssetText.Credit] = credit.Key;
        return slots;
    }

    /// <summary>Every single file value of the field with its slots (only those that have one).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<AssetText, string>> Slots(string schemaType, IReadOnlyList<AssetTextProperty> properties) =>
        properties.Where(p => p.IsAsset && !p.Multiple)
            .Select(p => (p.Key, Slots: SlotsOf(schemaType, properties, p.Key)))
            .Where(s => s.Slots.Count > 0)
            .ToDictionary(s => s.Key, s => s.Slots, StringComparer.Ordinal);

    public static IReadOnlyList<AssetTextProperty> Of(RenderField field) =>
        [.. field.Properties.Select(p => new AssetTextProperty(p.Key, p.Kind == PropertyKind.Asset, p.Multiple,
            p.Kind is PropertyKind.Text or PropertyKind.RichText, p.SchemaProperty))];

    public static IReadOnlyDictionary<string, IReadOnlyDictionary<AssetText, string>> Slots(RenderField field) => Slots(field.SchemaType, Of(field));

    /// <summary>The JSON name of a text in Media's texts and in <see cref="AssetPins"/>: <c>alt</c>, <c>caption</c>, <c>credit</c>.</summary>
    public static string Name(AssetText text) => text switch
    {
        AssetText.Alt => "alt",
        AssetText.Caption => "caption",
        _ => "credit"
    };
}

/// <summary>
/// What a published content pins of the files it names (MD2), kept in the content itself under <see cref="Key"/>
/// (<c>$assets</c>), by file id: the file version it went live with, and Media's texts then, per language.
/// <code>
/// "$assets": { "0193…": { "fileVersion": 3, "texts": { "ar": { "alt": "…", "caption": "…", "credit": "…" }, "en": { … } } } }
/// </code>
/// Content writes it into the published revision at publish (and re-resolves it on a republish); a draft has none. The
/// file values themselves stay file ids, so every reader of contents keeps working. A renderer fills each empty slot
/// (<see cref="AssetTexts"/>) from the pinned texts in the page's language (<see cref="Resolve(RenderContent, IRenderCatalog, string)"/>), and the
/// host asks Storage for the pinned versions (<see cref="Versions"/>, Storage's <c>?fileVersion=</c>).
/// </summary>
public static class AssetPins
{
    public const string Key = "$assets";

    /// <summary>One file's pin: its version (null: not pinned) and Media's texts by language.</summary>
    public sealed record Pin(int? FileVersion, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts)
    {
        /// <summary>A text in a culture (<c>ar-EG</c>), else its language (<c>ar</c>); never another language (a screen reader would read it wrongly).</summary>
        public string? Text(AssetText text, string culture)
        {
            var name = AssetTexts.Name(text);
            if (Texts.TryGetValue(culture, out var exact) && exact.TryGetValue(name, out var t) && !string.IsNullOrWhiteSpace(t)) return t;
            var dash = culture.IndexOf('-');
            return dash > 0 && Texts.TryGetValue(culture[..dash], out var parent) && parent.TryGetValue(name, out var p) && !string.IsNullOrWhiteSpace(p)
                ? p : null;
        }
    }

    /// <summary>The pins of one content (empty when it has none).</summary>
    public static IReadOnlyDictionary<string, Pin> Read(JsonElement content)
    {
        var pins = new Dictionary<string, Pin>(StringComparer.Ordinal);
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(Key, out var all) || all.ValueKind != JsonValueKind.Object) return pins;
        foreach (var file in all.EnumerateObject())
        {
            if (file.Value.ValueKind != JsonValueKind.Object) continue;
            int? version = file.Value.TryGetProperty("fileVersion", out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : null;
            var texts = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            if (file.Value.TryGetProperty("texts", out var byLanguage) && byLanguage.ValueKind == JsonValueKind.Object)
                foreach (var language in byLanguage.EnumerateObject().Where(l => l.Value.ValueKind == JsonValueKind.Object))
                    texts[language.Name] = language.Value.EnumerateObject()
                        .Where(t => t.Value.ValueKind == JsonValueKind.String)
                        .ToDictionary(t => t.Name, t => t.Value.GetString()!, StringComparer.Ordinal);
            pins[file.Name] = new Pin(version, texts);
        }
        return pins;
    }

    /// <summary>
    /// Writes (or replaces) the pins of a content: <paramref name="pins"/> by file id; none removes <see cref="Key"/>.
    /// Texts that are empty are left out.
    /// </summary>
    public static void Write(JsonObject content, IReadOnlyDictionary<string, Pin> pins)
    {
        content.Remove(Key);
        if (pins.Count == 0) return;
        var all = new JsonObject();
        foreach (var (id, pin) in pins.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var entry = new JsonObject();
            if (pin.FileVersion is { } version) entry["fileVersion"] = version;
            var texts = new JsonObject();
            foreach (var (language, values) in pin.Texts.OrderBy(t => t.Key, StringComparer.Ordinal))
            {
                var kept = values.Where(t => !string.IsNullOrWhiteSpace(t.Value)).OrderBy(t => t.Key, StringComparer.Ordinal).ToList();
                if (kept.Count == 0) continue;
                var one = new JsonObject();
                foreach (var (name, text) in kept) one[name] = text.Trim();
                texts[language] = one;
            }
            if (texts.Count > 0) entry["texts"] = texts;
            all[id] = entry;
        }
        content[Key] = all;
    }

    /// <summary>A content without its pins (a draft made from a published revision must not carry them).</summary>
    public static JsonElement Strip(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(Key, out _)) return content;
        var copy = JsonNode.Parse(content.GetRawText())!.AsObject();
        copy.Remove(Key);
        return JsonSerializer.SerializeToElement(copy);
    }

    /// <summary>
    /// The file versions a tree pins, by file id (the host asks Storage for these: <c>?fileVersion=</c>). A file pinned at
    /// two versions in one tree (contents published at different times) gets the newest.
    /// </summary>
    public static IReadOnlyDictionary<string, int> Versions(RenderContent root)
    {
        var versions = new Dictionary<string, int>(StringComparer.Ordinal);
        void Walk(RenderContent c, int depth)
        {
            if (depth > 12) return;
            foreach (var (id, pin) in Read(c.Content))
                if (pin.FileVersion is { } v && (!versions.TryGetValue(id, out var known) || v > known)) versions[id] = v;
            foreach (var child in c.Children ?? []) Walk(child, depth + 1);
        }
        Walk(root, 1);
        return versions;
    }

    /// <summary>
    /// The tree with every empty slot (<see cref="AssetTexts"/>) of a file value filled from the content's pins in
    /// <paramref name="culture"/>: what readers see when a block leaves its caption, alt or credit to Media. A slot the
    /// content fills itself (an override) is kept. Contents without pins are returned as they are.
    /// </summary>
    public static RenderContent Resolve(RenderContent root, IRenderCatalog catalog, string culture) =>
        Resolve(root, (key, version) => catalog.Field(key, version), culture, 1);

    private static RenderContent Resolve(RenderContent c, Func<string, int, RenderField?> fields, string culture, int depth)
    {
        if (depth > 12) return c;
        var children = c.Children?.Select(child => Resolve(child, fields, culture, depth + 1)).ToList();
        var childrenChanged = children is not null && children.Where((child, i) => !ReferenceEquals(child, c.Children![i])).Any();
        var content = c.Content;
        var contentChanged = false;
        var pins = Read(content);
        if (pins.Count > 0 && fields(c.Field, c.FieldVersion) is { } field)
        {
            var filled = Fill(content, AssetTexts.Slots(field), pins, culture);
            if (filled is { } changed)
            {
                content = changed;
                contentChanged = true;
            }
        }
        return !childrenChanged && !contentChanged ? c : c with { Content = content, Children = childrenChanged ? children : c.Children };
    }

    /// <summary>The content with its empty slots filled from <paramref name="pins"/>; null when nothing changed.</summary>
    public static JsonElement? Fill(JsonElement content, IReadOnlyDictionary<string, IReadOnlyDictionary<AssetText, string>> slots,
        IReadOnlyDictionary<string, Pin> pins, string culture)
    {
        if (content.ValueKind != JsonValueKind.Object || slots.Count == 0 || pins.Count == 0) return null;
        JsonObject? copy = null;
        foreach (var (assetKey, assetSlots) in slots)
        {
            if (Values.Id(Values.Get(content, assetKey)) is not { Length: > 0 } id || !pins.TryGetValue(id, out var pin)) continue;
            foreach (var (text, slotKey) in assetSlots)
            {
                if (Values.Text(Values.Get(content, slotKey)) is { Length: > 0 }) continue; // the content's own: an override
                if (pin.Text(text, culture) is not { } inherited) continue;
                copy ??= JsonNode.Parse(content.GetRawText())!.AsObject();
                copy[slotKey] = inherited;
            }
        }
        return copy is null ? null : JsonSerializer.SerializeToElement(copy);
    }
}
