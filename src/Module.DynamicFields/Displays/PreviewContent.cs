using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>
/// What the Displays tab's live preview renders: the field version as rendering reads it, a content to show (sample
/// values, or a post's), the files, keywords and people it names, and a catalog holding the display being edited.
/// </summary>
public static class PreviewContent
{
    /// <summary>A field version as rendering reads it (the API's snapshot JSON; members rendering doesn't use are ignored).</summary>
    public static RM.RenderField Field(FieldSnapshot snapshot) =>
        JsonSerializer.Deserialize<RM.RenderField>(JsonSerializer.Serialize(snapshot), RM.RenderJson.Options)!;

    /// <summary>
    /// Sample values for every property of the field, in the preview's language: a headline-like text for the title,
    /// a paragraph for formatted text, today's date, an example image and so on. Lists get two values.
    /// </summary>
    public static RM.RenderContent Sample(RM.RenderField field, string language)
    {
        var ar = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var content = new JsonObject();
        var now = DateTimeOffset.UtcNow;
        foreach (var p in field.Properties)
        {
            JsonNode? one = p.Kind switch
            {
                RM.PropertyKind.Text when p.SchemaProperty is "headline" or "name" => ar ? "عنوان رئيسي تجريبي للمعاينة" : "A sample headline for the preview",
                RM.PropertyKind.Text => ar ? "نص تجريبي لهذه القيمة" : $"Sample {p.Label.ToLowerInvariant()}",
                RM.PropertyKind.RichText => ar
                    ? "<p>هذه فقرة تجريبية تُظهر كيف يبدو النص المنسق في هذا العرض. <strong>نص عريض</strong> ورابط.</p>"
                    : "<p>This sample paragraph shows how formatted text looks in this display, with <strong>bold words</strong> and more.</p>",
                RM.PropertyKind.Integer => 4,
                RM.PropertyKind.Decimal => 4.5,
                RM.PropertyKind.Boolean => true,
                RM.PropertyKind.Date => now.ToString("yyyy-MM-dd"),
                RM.PropertyKind.DateTime => now.AddHours(-2).ToString("O"),
                RM.PropertyKind.Url => "https://example.com/",
                RM.PropertyKind.Choice or RM.PropertyKind.Lookup => ar ? "خيار" : "Option",
                RM.PropertyKind.Asset => SampleImageId,
                RM.PropertyKind.Keyword or RM.PropertyKind.Term => SampleConceptId,
                RM.PropertyKind.User => SampleUserId,
                RM.PropertyKind.Reference => new JsonObject { ["key"] = SamplePostId, ["text"] = ar ? "منشور مرتبط تجريبي" : "A sample related post" },
                _ => null
            };
            if (one is null) continue;
            if (p.Multiple)
            {
                var second = p.Kind switch
                {
                    RM.PropertyKind.Keyword or RM.PropertyKind.Term => (JsonNode)SampleConceptId2,
                    RM.PropertyKind.User => SampleUserId2,
                    RM.PropertyKind.Reference => new JsonObject { ["key"] = SamplePostId2, ["text"] = ar ? "منشور مرتبط آخر" : "Another related post" },
                    _ => one.DeepClone()
                };
                content[p.Key] = new JsonArray(one, second);
            }
            else content[p.Key] = one;
        }
        return new RM.RenderContent(field.Key, field.Version, JsonSerializer.SerializeToElement(content), default, null, "preview");
    }

    private const string SampleImageId = "preview-image", SampleConceptId = "preview-concept-1", SampleConceptId2 = "preview-concept-2",
        SampleUserId = "preview-user-1", SampleUserId2 = "preview-user-2", SamplePostId = "preview-post-1", SamplePostId2 = "preview-post-2";

    /// <summary>The image, keywords and people the sample values name (an inline SVG picture, so the preview needs no file service).</summary>
    public static RenderSources SampleSources(string language)
    {
        var ar = language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        const string svg = "<svg xmlns='http://www.w3.org/2000/svg' width='1600' height='900' viewBox='0 0 16 9'>"
            + "<defs><linearGradient id='g' x2='1' y2='1'><stop offset='0' stop-color='%2390caf9'/><stop offset='1' stop-color='%231565c0'/></linearGradient></defs>"
            + "<rect width='16' height='9' fill='url(%23g)'/><circle cx='11.5' cy='3' r='1.4' fill='%23fff59d'/>"
            + "<path d='M0 9 5 4l3 3 2-2 6 4z' fill='%230d47a1' opacity='.7'/></svg>";
        var url = "data:image/svg+xml;utf8," + svg.Replace("<", "%3C").Replace(">", "%3E").Replace("'", "%27").Replace(" ", "%20");
        return new RenderSources
        {
            Images = new Dictionary<string, RenderImage>
            {
                [SampleImageId] = new(SampleImageId, 1600, 900, Url: url, Alt: ar ? "صورة تجريبية" : "A sample picture")
            },
            Files = new Dictionary<string, RenderFile> { [SampleImageId] = new(url, "sample.svg", "image/svg+xml", 1600, 900) },
            Concepts = new Dictionary<string, RenderConcept>
            {
                [SampleConceptId] = new(ar ? "اقتصاد" : "Economy"),
                [SampleConceptId2] = new(ar ? "تقنية" : "Technology"),
            },
            Users = new Dictionary<string, RenderPerson>
            {
                [SampleUserId] = new(ar ? "سارة أحمد" : "Sara Ahmed"),
                [SampleUserId2] = new(ar ? "عمر خالد" : "Omar Khaled"),
            },
            Posts = new Dictionary<string, RenderPost>
            {
                [SamplePostId] = new(ar ? "منشور مرتبط تجريبي" : "A sample related post", "#",
                    ar ? "ملخص قصير للمنشور المرتبط كما يظهر في البطاقة." : "A short summary of the related post, as its card shows it.",
                    new RenderImage(SampleImageId, 1600, 900, Url: url)),
                [SamplePostId2] = new(ar ? "منشور مرتبط آخر" : "Another related post", "#")
            }
        };
    }

    /// <summary>
    /// A content of this field in a post as Content serves it (<c>GET /api/content/posts/{id}</c>: its <c>document</c>,
    /// whose nodes name their field as <c>schemaId</c>): the root when it is of the field, else the first node of the
    /// field, depth first; null when the post has none.
    /// </summary>
    public static RM.RenderContent? FromPost(JsonElement post, string fieldKey)
    {
        if (!post.TryGetProperty("document", out var document) || document.ValueKind != JsonValueKind.Object) return null;
        return Find(document, fieldKey, 0);
    }

    private static RM.RenderContent? Find(JsonElement node, string fieldKey, int depth)
    {
        if (depth > 12) return null;
        if (Text(node, "schemaId") == fieldKey) return ToContent(node, depth);
        if (node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            foreach (var child in children.EnumerateArray())
                if (Find(child, fieldKey, depth + 1) is { } found) return found;
        return null;
    }

    private static RM.RenderContent ToContent(JsonElement node, int depth)
    {
        var children = new List<RM.RenderContent>();
        if (depth < 12 && node.TryGetProperty("children", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var child in list.EnumerateArray())
                if (Text(child, "schemaId") is { Length: > 0 }) children.Add(ToContent(child, depth + 1));
        return new RM.RenderContent(
            Text(node, "schemaId")!,
            node.TryGetProperty("schemaVersion", out var v) && v.TryGetInt32(out var n) ? n : 0,
            node.TryGetProperty("content", out var c) ? c.Clone() : JsonSerializer.SerializeToElement(new { }),
            node.TryGetProperty("style", out var s) && s.ValueKind == JsonValueKind.Object ? s.Clone() : default,
            children.Count == 0 ? null : children,
            Text(node, "nodeId"));
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>The catalog the preview renders from: the field version, and the display being edited as its draft.</summary>
    public static RenderCatalog Catalog(RM.RenderField field, DisplayEditor display) =>
        new RenderCatalog().Add(field).Add(field.Key, field.Version, display.Key, display.ToRendered());
}
