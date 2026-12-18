using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

/// <summary>
/// MD2 on the server side of DynamicFields: a file value's alternative text, caption and credit "slots" (the same rule as
/// the rendering library's <c>AssetTexts</c>: <c>{key}Alt</c>, <c>alt</c>, an ImageObject's <c>description</c>;
/// <c>{key}Caption</c>, or with one file value <c>caption</c> / schema.org <c>caption</c>; <c>{key}Credit</c>, or
/// <c>credit</c> / <c>creditText</c>), and the pins a published content keeps under <see cref="PinsKey"/>.
/// <para>An empty slot inherits the file's text from Media, so a required one (an image's alt) is not missing while the
/// file is set: Content checks it at publish, when it knows Media's text. And the pins are not a value of the field.</para>
/// </summary>
public static class ContentAssetTexts
{
    /// <summary>Where a published content keeps its pinned file versions and Media's texts (see the rendering library's <c>AssetPins</c>).</summary>
    public const string PinsKey = "$assets";

    /// <summary>The slot keys of every single file value of the field: file key → (text name → slot key).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Slots(FieldSnapshot field)
    {
        var result = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
        foreach (var asset in field.Properties.Where(p => p.Kind == PropertyKind.Asset && !p.Multiple))
        {
            var slots = SlotsOf(field.SchemaType, field.Properties, asset);
            if (slots.Count > 0) result[asset.Key] = slots;
        }
        return result;
    }

    /// <summary>The slot keys of one single file value: text name (<c>alt</c>, <c>caption</c>, <c>credit</c>) → value key.</summary>
    public static IReadOnlyDictionary<string, string> SlotsOf(string schemaType, IReadOnlyList<FieldProperty> properties, FieldProperty asset)
    {
        FieldProperty? Text(string key) => properties.FirstOrDefault(p =>
            p.Key == key && p.Key != asset.Key && !p.Multiple && p.Kind is PropertyKind.Text or PropertyKind.RichText);
        FieldProperty? Schema(string name) => properties.FirstOrDefault(p =>
            p.SchemaProperty == name && p.Key != asset.Key && !p.Multiple && p.Kind is PropertyKind.Text or PropertyKind.RichText);
        var single = properties.Count(p => p.Kind == PropertyKind.Asset) == 1;
        var alt = Text(asset.Key + "Alt") ?? Text("alt") ?? (schemaType.EndsWith("ImageObject", StringComparison.Ordinal) ? Schema("description") : null);
        var caption = Text(asset.Key + "Caption") ?? (single ? Text("caption") ?? Schema("caption") : null);
        var credit = Text(asset.Key + "Credit") ?? (single ? Text("credit") ?? Schema("creditText") : null);
        var slots = new Dictionary<string, string>(StringComparer.Ordinal);
        if (alt is not null) slots["alt"] = alt.Key;
        if (caption is not null && caption.Key != alt?.Key) slots["caption"] = caption.Key;
        if (credit is not null && credit.Key != alt?.Key && credit.Key != caption?.Key) slots["credit"] = credit.Key;
        return slots;
    }

    /// <summary>The slot keys whose file value is set in this content: they inherit Media's text when empty.</summary>
    public static IReadOnlySet<string> Inheriting(FieldSnapshot field, JsonElement content)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        if (content.ValueKind != JsonValueKind.Object) return keys;
        foreach (var (asset, slots) in Slots(field))
            if (content.TryGetProperty(asset, out var value)
                && ((value.ValueKind == JsonValueKind.String && value.GetString()!.Trim().Length > 0)
                    || WithdrawnAssets.Is(value))) // MD3: a withdrawn file's texts are dropped; the editor replaces the file
                keys.UnionWith(slots.Values);
        return keys;
    }

    /// <summary>
    /// The content with each empty slot filled from its pins in <paramref name="language"/> (or its parent language);
    /// null when nothing changed. Used where DynamicFields itself builds output from a published content (JSON-LD).
    /// </summary>
    public static JsonElement? Fill(FieldSnapshot field, JsonElement content, string? language)
    {
        if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(PinsKey, out var pins) || pins.ValueKind != JsonValueKind.Object
            || string.IsNullOrWhiteSpace(language))
            return null;
        JsonObject? copy = null;
        foreach (var (asset, slots) in Slots(field))
        {
            if (!content.TryGetProperty(asset, out var value) || value.ValueKind != JsonValueKind.String
                || !pins.TryGetProperty(value.GetString()!, out var pin) || !pin.TryGetProperty("texts", out var texts) || texts.ValueKind != JsonValueKind.Object)
                continue;
            foreach (var (name, slot) in slots)
            {
                if (content.TryGetProperty(slot, out var own) && own.ValueKind == JsonValueKind.String && own.GetString()!.Trim().Length > 0) continue;
                if (TextIn(texts, language, name) is not { } inherited) continue;
                copy ??= JsonNode.Parse(content.GetRawText())!.AsObject();
                copy[slot] = inherited;
            }
        }
        return copy is null ? null : JsonSerializer.SerializeToElement(copy);
    }

    /// <summary>The tree with every node's empty slots filled from its pins (see <see cref="Fill"/>).</summary>
    public static ContentNode Resolve(ContentNode node, Func<string, int, FieldSnapshot?> resolve, string? language, int depth = 1)
    {
        if (depth > 32 || string.IsNullOrWhiteSpace(language)) return node;
        var children = node.Children?.Select(c => c is null ? c! : Resolve(c, resolve, language, depth + 1)).ToList();
        var content = resolve(node.Field ?? "", node.FieldVersion) is { } field && Fill(field, node.Content, language) is { } filled ? filled : node.Content;
        return node with { Content = content, Children = children ?? node.Children };
    }

    private static string? TextIn(JsonElement texts, string language, string name)
    {
        foreach (var tag in new[] { language, language.Split('-')[0] }.Distinct(StringComparer.OrdinalIgnoreCase))
            foreach (var entry in texts.EnumerateObject())
                if (string.Equals(entry.Name, tag, StringComparison.OrdinalIgnoreCase) && entry.Value.ValueKind == JsonValueKind.Object
                    && entry.Value.TryGetProperty(name, out var text) && text.ValueKind == JsonValueKind.String && text.GetString()!.Trim().Length > 0)
                    return text.GetString()!.Trim();
        return null;
    }
}
