using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;

/// <summary>
/// What the builder needs besides the content. <paramref name="Assets"/>: the files Asset values name, by id (a value
/// whose file is not given is left out). <paramref name="Names"/>: the names of the Keyword concepts and Taxonomy terms
/// the values name, by id (left out when not given). <paramref name="Url"/>: the post's canonical address
/// (<c>url</c> and <c>mainEntityOfPage</c>). <paramref name="Language"/>: its BCP 47 language (<c>inLanguage</c>, unless
/// a value gives it). <paramref name="Placeholders"/>: an empty or unknown value shows as <c>‹label›</c> instead of being
/// left out (the field builder's preview). <paramref name="Presence"/>: a file or a name that is not given still counts
/// (a file as <c>urn:dynamicfields:file:{id}</c>, a name as its id), for checks that ask whether a property is there,
/// not what it says (<see cref="RichResults"/>).
/// </summary>
public sealed record JsonLdOptions(
    IReadOnlyDictionary<string, JsonLdAsset>? Assets = null,
    IReadOnlyDictionary<string, string>? Names = null,
    string? Url = null,
    string? Language = null,
    bool Placeholders = false,
    bool Presence = false,
    IReadOnlyDictionary<string, JsonLdReference>? References = null,
    IReadOnlyDictionary<string, string>? KindTypes = null)
{
    /// <summary>What the caller gave about a referenced post, by its id; null when nothing.</summary>
    public JsonLdReference? ReferenceOf(string id) => References?.GetValueOrDefault(id);

    /// <summary>
    /// The schema.org type of the posts a Reference may name, from the published post kinds (<see cref="KindTypes"/>):
    /// the type every allowed kind shares, so a reference to news only is a NewsArticle even when the caller gave no type.
    /// Null when the reference allows any kind, a kind is unknown, or the kinds differ.
    /// </summary>
    public string? KindTypeOf(ReferenceTarget? target)
    {
        if (target?.PostKinds is not { Count: > 0 } kinds || KindTypes is null) return null;
        string? type = null;
        foreach (var kind in kinds)
        {
            if (!KindTypes.TryGetValue(kind, out var t) || string.IsNullOrWhiteSpace(t) || (type is not null && type != t)) return null;
            type = t;
        }
        return type;
    }

    /// <summary>The file an Asset value names: the one given, else (with <see cref="Presence"/>) a stand-in; null when unknown.</summary>
    public JsonLdAsset? AssetOf(string id) =>
        Assets?.GetValueOrDefault(id) ?? (Presence ? new JsonLdAsset($"urn:dynamicfields:file:{Uri.EscapeDataString(id)}") : null);

    /// <summary>The name of a keyword or term: the one given, else (with <see cref="Presence"/>) its id; null when unknown.</summary>
    public string? NameOf(string id) => Names?.GetValueOrDefault(id) ?? (Presence ? id : null);
}

/// <summary>The JSON-LD of a post, and the nodes the builder could not read (their field version is not published).</summary>
public sealed record JsonLdDocument(JsonObject JsonLd, IReadOnlyList<ContentIssue> Skipped);

/// <summary>
/// A post as schema.org JSON-LD, from its kind (the root field) and each content's schema.org mapping. Pure: it reads
/// published field versions and what <see cref="JsonLdOptions"/> gives, and stores nothing.
/// <list type="bullet">
///   <item>The root's values go under their <see cref="FieldProperty.SchemaProperty"/>, converted by kind: an image file
///   is an ImageObject, a person a Person, rich text plain text, a keyword or term its name, a lookup item its text. A User value is left out,
///   even when it names a schema.org property: JSON-LD never carries user ids.</item>
///   <item>The contents, in reading order (the tree's order, depth first): an image (ImageObject) is added to
///   <c>image</c>, a video to <c>video</c>, an audio to <c>audio</c> (each only when its file is given); a gallery's
///   media to <c>associatedMedia</c>; a
///   quotation to <c>citation</c>; an editor's correction or clarification (<c>CorrectionComment</c>, not an update) to
///   <c>correction</c>; any other content's text (its <c>text</c> and <c>headline</c> values) to
///   <c>articleBody</c> (<c>text</c> when the kind is not an Article), paragraphs separated by a blank line.</item>
/// </list>
/// </summary>
public static partial class JsonLdBuilder
{
    public const string Context = "https://schema.org";

    /// <summary>schema.org properties whose file is an ImageObject (with its size), not a bare address.</summary>
    private static readonly HashSet<string> ImageProperties = new(StringComparer.Ordinal) { "image", "logo", "photo", "primaryImageOfPage" };

    private static readonly HashSet<string> PersonProperties = new(StringComparer.Ordinal)
        { "author", "creator", "contributor", "editor", "spokenByCharacter", "actor", "director", "illustrator", "translator" };

    private static readonly HashSet<string> OrganizationProperties = new(StringComparer.Ordinal) { "publisher", "copyrightHolder", "sourceOrganization" };

    private static readonly HashSet<string> ThingProperties = new(StringComparer.Ordinal) { "about", "mentions" };

    /// <summary>The values of a content that are its reading text.</summary>
    private static readonly HashSet<string> TextProperties = new(StringComparer.Ordinal) { "text", "headline", "articleBody" };

    /// <summary>The JSON-LD of a post whose root is made with a published field version (resolved like the children).</summary>
    public static JsonLdDocument Build(ContentNode root, Func<string, int, FieldSnapshot?> resolve, JsonLdOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        var field = resolve(root.Field ?? "", root.FieldVersion)
            ?? throw new DomainException($"Field '{root.Field}' version {root.FieldVersion} is not published.");
        return Build(field, root, resolve, options);
    }

    /// <summary>
    /// The JSON-LD of a post with its root field given (a draft, for the builder's preview); children are resolved by
    /// <paramref name="resolve"/>.
    /// </summary>
    public static JsonLdDocument Build(FieldSnapshot rootField, ContentNode root, Func<string, int, FieldSnapshot?> resolve, JsonLdOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(rootField);
        ArgumentNullException.ThrowIfNull(root);
        options ??= new JsonLdOptions();
        // A published content's empty caption, alt or credit is Media's, pinned at publish (MD2).
        root = ContentAssetTexts.Resolve(root, (key, version) => key == root.Field && version == root.FieldVersion ? rootField : resolve(key, version),
            options.Language);
        var walk = new Walk(resolve, options);

        var ld = new JsonObject { ["@context"] = Context, ["@type"] = rootField.SchemaType };
        if (options.Url is { Length: > 0 } url)
        {
            ld["url"] = url;
            ld["mainEntityOfPage"] = new JsonObject { ["@type"] = "WebPage", ["@id"] = url };
        }
        walk.Values(ld, rootField, root.Content);
        if (options.Language is { Length: > 0 } language && ld["inLanguage"] is null) ld["inLanguage"] = language;

        var body = new List<string>();
        walk.Contents(ld, root.Children ?? [], "", depth: 2, body);
        if (body.Count > 0)
        {
            var name = IsArticle(rootField.SchemaType) ? "articleBody" : "text";
            if (ld[name] is JsonValue own && own.TryGetValue<string>(out var lead) && lead.Length > 0) body.Insert(0, lead);
            ld[name] = string.Join("\n\n", body);
        }
        // W9 P2: a post with no image of its own (nor in its contents) has its kind's fallback image, as the page's head.
        if (ld["image"] is null && rootField.SeoDefaults?.Image is { Length: > 0 } kindImage && options.AssetOf(kindImage) is { } fallback)
        {
            var image = new JsonObject { ["@type"] = "ImageObject", ["url"] = fallback.Url };
            if (fallback.Width is { } width) image["width"] = width;
            if (fallback.Height is { } height) image["height"] = height;
            ld["image"] = image;
        }
        return new JsonLdDocument(ld, walk.Skipped);
    }

    /// <summary>Whether a type is an Article (NewsArticle, BlogPosting, ...), which has <c>articleBody</c>.</summary>
    public static bool IsArticle(string schemaType) => Is(schemaType, "Article");

    private static bool Is(string schemaType, string ancestor) =>
        schemaType == ancestor || SchemaOrgCatalog.PathOf(schemaType).Contains(ancestor);

    private enum ContentRole { Image, Video, Audio, Gallery, Quote, Correction, Text }

    /// <summary>
    /// Whether an editor's note is a correction for JSON-LD (proposal #20): its kind (its first choice value) is not
    /// <c>update</c>. An update adds to the post rather than correcting it; the post's <c>dateModified</c> says it changed.
    /// </summary>
    public static bool IsCorrection(FieldSnapshot field, JsonElement content) =>
        field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Choice) is not { } kind
        || content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(kind.Key, out var v)
        || v.ValueKind != JsonValueKind.String || v.GetString() != "update";

    private static ContentRole RoleOf(string schemaType) =>
        Is(schemaType, "ImageObject") ? ContentRole.Image
        : Is(schemaType, "VideoObject") ? ContentRole.Video
        : Is(schemaType, "AudioObject") ? ContentRole.Audio
        : Is(schemaType, "MediaGallery") ? ContentRole.Gallery
        : Is(schemaType, "Quotation") ? ContentRole.Quote
        : Is(schemaType, "CorrectionComment") ? ContentRole.Correction
        : ContentRole.Text;

    /// <summary>One build: the resolver, the options and the nodes skipped so far.</summary>
    private sealed class Walk(Func<string, int, FieldSnapshot?> resolve, JsonLdOptions options)
    {
        private int _nodes = 1;

        public List<ContentIssue> Skipped { get; } = [];

        public void Contents(JsonObject ld, IReadOnlyList<ContentNode> children, string path, int depth, List<string> body)
        {
            if (depth > ContentTreeValidator.MaxDepth) return;
            for (var i = 0; i < children.Count; i++)
            {
                if (children[i] is not { } child || ++_nodes > ContentTreeValidator.MaxNodes) continue;
                var at = $"{path}/children/{i}";
                if (resolve(child.Field ?? "", child.FieldVersion) is not { } field)
                {
                    Skipped.Add(IssueCodes.FieldNotPublished.At($"{at}/field", ("field", child.Field), ("version", child.FieldVersion)));
                    continue;
                }
                switch (RoleOf(field.SchemaType))
                {
                    case ContentRole.Image: AddMedia(ld, "image", field, child); break;
                    case ContentRole.Video: AddMedia(ld, "video", field, child); break;
                    case ContentRole.Audio: AddMedia(ld, "audio", field, child); break;
                    case ContentRole.Gallery:
                        GalleryMedia(ld, child, at, depth + 1);
                        break;
                    case ContentRole.Quote:
                        var quote = new JsonObject { ["@type"] = field.SchemaType };
                        Values(quote, field, child.Content);
                        Add(ld, "citation", quote);
                        break;
                    case ContentRole.Correction:
                        // Proposal #20: the post's schema.org correction, { @type: CorrectionComment, text, datePublished }.
                        if (!IsCorrection(field, child.Content)) break;
                        var note = new JsonObject { ["@type"] = "CorrectionComment" };
                        Values(note, field, child.Content);
                        if (note["text"] is not null || options.Placeholders) Add(ld, "correction", note);
                        break;
                    default:
                        // A content's post references are the post's: under their relation on the root.
                        foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Reference))
                            References(ld, p, child.Content);
                        foreach (var p in field.Properties.Where(p => p.Kind != PropertyKind.User && p.SchemaProperty is { } sp && TextProperties.Contains(sp)))
                            foreach (var text in Texts(child.Content, p))
                                body.Add(text);
                        Contents(ld, child.Children ?? [], at, depth + 1, body);
                        break;
                }
            }
        }

        /// <summary>A gallery's images and videos, each to <c>associatedMedia</c>.</summary>
        private void GalleryMedia(JsonObject ld, ContentNode gallery, string path, int depth)
        {
            if (depth > ContentTreeValidator.MaxDepth) return;
            var items = gallery.Children ?? [];
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i] is not { } item || ++_nodes > ContentTreeValidator.MaxNodes) continue;
                if (resolve(item.Field ?? "", item.FieldVersion) is not { } field)
                {
                    Skipped.Add(IssueCodes.FieldNotPublished.At($"{path}/children/{i}/field", ("field", item.Field), ("version", item.FieldVersion)));
                    continue;
                }
                if (RoleOf(field.SchemaType) is ContentRole.Image or ContentRole.Video or ContentRole.Audio)
                    AddMedia(ld, "associatedMedia", field, item);
            }
        }

        /// <summary>
        /// A media content as its own object (its values, and its file's address and size) added under
        /// <paramref name="name"/>; left out when its file is not known, since a media object without its file says
        /// nothing a reader can use.
        /// </summary>
        private void AddMedia(JsonObject ld, string name, FieldSnapshot field, ContentNode node)
        {
            // MD3: a media content whose file was withdrawn is left out as a whole.
            if (field.Properties.Any(p => p.SchemaProperty == "contentUrl" && p.Kind == PropertyKind.Asset
                && node.Content.ValueKind == JsonValueKind.Object && node.Content.TryGetProperty(p.Key, out var file) && WithdrawnAssets.Is(file))) return;
            var media = new JsonObject { ["@type"] = field.SchemaType };
            Values(media, field, node.Content, contentFile: true);
            if (media["contentUrl"] is null && !options.Placeholders) return;
            Add(ld, name, media);
        }

        /// <summary>Every mapped value of <paramref name="field"/> in <paramref name="content"/>, under its schema.org name.</summary>
        public void Values(JsonObject target, FieldSnapshot field, JsonElement content, bool contentFile = false)
        {
            foreach (var p in field.Properties)
            {
                if (p.Kind == PropertyKind.Reference)
                {
                    References(target, p, content);
                    continue;
                }
                // A User value is never published as JSON-LD (no user ids in public data, not even as a placeholder).
                if (p.SchemaProperty is not { } name || p.Kind == PropertyKind.User) continue;
                var value = content.ValueKind == JsonValueKind.Object && content.TryGetProperty(p.Key, out var v) ? v : default;
                // MD3: a withdrawn file is left out (never a placeholder text, even in a preview).
                if (p.Kind == PropertyKind.Asset && WithdrawnAssets.Is(value)) continue;

                if (contentFile && name == "contentUrl" && p.Kind == PropertyKind.Asset)
                {
                    ContentFile(target, p, value);
                    continue;
                }

                List<JsonNode> items = value.ValueKind switch
                {
                    JsonValueKind.Array => [.. value.EnumerateArray().Where(i => p.Kind != PropertyKind.Asset || !WithdrawnAssets.Is(i))
                        .Select(i => Convert(p, name, i)).OfType<JsonNode>()],
                    JsonValueKind.Undefined or JsonValueKind.Null => [],
                    _ => Convert(p, name, value) is { } one ? [one] : []
                };
                if (items.Count == 0)
                {
                    if (options.Placeholders) Add(target, name, Placeholder(p));
                    continue;
                }
                // An image value's own description and keywords go with its ImageObject. A preview knows no file's
                // address: there, an image with texts of its own is an ImageObject around the placeholder.
                if (p.Kind == PropertyKind.Asset && !p.Multiple && ImageProperties.Contains(name))
                {
                    if (items is [JsonObject picture]) ImageTexts(picture, field, content, p.Key);
                    else if (options.Placeholders && items is [JsonValue unresolved])
                    {
                        var preview = new JsonObject { ["@type"] = "ImageObject", ["url"] = unresolved.DeepClone() };
                        ImageTexts(preview, field, content, p.Key);
                        if (preview.Count > 2) items = [preview];
                    }
                }
                if (target[name] is not null) foreach (var item in items) Add(target, name, item);
                else target[name] = p.Multiple ? new JsonArray([.. items]) : items[0];
            }
            // An image content's object is the image itself.
            if (contentFile && Is(field.SchemaType, "ImageObject")
                && field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Asset && p.SchemaProperty == "contentUrl") is { } file)
                ImageTexts(target, field, content, file.Key);
        }

        /// <summary>
        /// The image's description and keywords, from the values beside it (<see cref="ImageValues"/>): the description,
        /// else the alternative text (what the picture shows), and the keywords' names. Nothing changes for an image that
        /// keeps neither of its own.
        /// </summary>
        private void ImageTexts(JsonObject image, FieldSnapshot field, JsonElement content, string assetKey)
        {
            var texts = ImageValues.Of(field.SchemaType, field.Properties, assetKey);
            if (!texts.HasOwn || content.ValueKind != JsonValueKind.Object) return;
            FieldProperty? Of(string? key) => key is null ? null : field.Properties.FirstOrDefault(p => p.Key == key);
            string? Plain(FieldProperty? p) =>
                p is null || !content.TryGetProperty(p.Key, out var v) || v.ValueKind != JsonValueKind.String ? null
                : (p.Kind == PropertyKind.RichText ? PlainText(v.GetString()!) : v.GetString()!.Trim()) is { Length: > 0 } text ? text : null;

            if (texts.Description is not null && (Plain(Of(texts.Description)) ?? Plain(Of(texts.Alt))) is { } description)
                image["description"] = description;

            if (Of(texts.Keywords) is not { } keywords) return;
            List<string> words = [];
            if (content.TryGetProperty(keywords.Key, out var held))
                foreach (var item in held.ValueKind == JsonValueKind.Array ? held.EnumerateArray() : Enumerable.Repeat(held, 1))
                {
                    if (item.ValueKind != JsonValueKind.String || item.GetString()?.Trim() is not { Length: > 0 } text) continue;
                    if (keywords.Kind == PropertyKind.Keyword) text = KeywordWord(keywords, text) ?? "";
                    if (text.Length > 0) words.Add(text);
                }
            if (words.Count == 0) image.Remove("keywords");
            else image["keywords"] = keywords.Multiple ? new JsonArray([.. words.Select(w => (JsonNode)w)]) : words[0];
        }

        /// <summary>
        /// A keyword's name. Concept ids are numbers, so a value that is not one is a word the author typed (the image
        /// dialog takes words where no keyword picker is installed) and is its own name; an unknown concept says nothing
        /// (in a preview: its placeholder, as a post's own keywords show there).
        /// </summary>
        private string? KeywordWord(FieldProperty keywords, string value) =>
            options.NameOf(value) ?? (!long.TryParse(value, out _) ? value
                : options.Placeholders ? Placeholder(keywords, value).GetValue<string>() : null);

        /// <summary>
        /// A Reference value's posts, each typed as the caller gave it, else as the post kinds it allows (<see
        /// cref="JsonLdOptions.KindTypeOf"/>), else CreativeWork, with the address and headline the caller gave (else the
        /// headline it was picked with) added under its relation: <c>mentions</c>, <c>citation</c> or <c>isPartOf</c>.
        /// </summary>
        private void References(JsonObject target, FieldProperty p, JsonElement content)
        {
            var name = ReferenceTarget.SchemaName((p.Reference ?? new ReferenceTarget()).Relation);
            var value = content.ValueKind == JsonValueKind.Object && content.TryGetProperty(p.Key, out var v) ? v : default;
            List<JsonElement> items = value.ValueKind switch
            {
                JsonValueKind.Array => [.. value.EnumerateArray()],
                JsonValueKind.Object => [value],
                _ => []
            };
            var added = false;
            foreach (var item in items)
                if (ReferenceNode(item, p.Reference) is { } work)
                {
                    Add(target, name, work);
                    added = true;
                }
            if (!added && options.Placeholders) Add(target, name, Placeholder(p));
        }

        private JsonObject? ReferenceNode(JsonElement item, ReferenceTarget? target)
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("key", out var k) || k.ValueKind != JsonValueKind.String
                || k.GetString() is not { Length: > 0 } key) return null;
            var known = options.ReferenceOf(key);
            var picked = item.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            var headline = known?.Headline is { Length: > 0 } current ? current : picked;
            var url = known?.Url is { Length: > 0 } address && Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                ? address : null;
            if (string.IsNullOrWhiteSpace(headline) && url is null) return null;
            var work = new JsonObject { ["@type"] = known?.Type is { Length: > 0 } type ? type : options.KindTypeOf(target) ?? "CreativeWork" };
            if (url is not null)
            {
                work["@id"] = url;
                work["url"] = url;
            }
            if (!string.IsNullOrWhiteSpace(headline)) work["headline"] = headline.Trim();
            return work;
        }

        /// <summary>A media content's own file: contentUrl, and for an image or a video its url, width and height.</summary>
        private void ContentFile(JsonObject media, FieldProperty p, JsonElement value)
        {
            var id = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            if (id is null || options.AssetOf(id) is not { } asset)
            {
                if (options.Placeholders) media["contentUrl"] = Placeholder(p, id);
                return;
            }
            media["contentUrl"] = asset.Url;
            if (media["@type"]?.GetValue<string>() is { } type && Is(type, "ImageObject")) media["url"] = asset.Url;
            if (asset.Width is { } width) media["width"] = width;
            if (asset.Height is { } height) media["height"] = height;
            if (asset.EncodingFormat is { Length: > 0 } format) media["encodingFormat"] = format;
        }

        /// <summary>One value as schema.org expects it under <paramref name="name"/>; null when there is nothing to say.</summary>
        private JsonNode? Convert(FieldProperty p, string name, JsonElement value)
        {
            switch (p.Kind)
            {
                case PropertyKind.Asset:
                    var id = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                    if (id is null || options.AssetOf(id) is not { } asset)
                        return options.Placeholders ? Placeholder(p, id) : null;
                    if (!ImageProperties.Contains(name)) return asset.Url;
                    var image = new JsonObject { ["@type"] = "ImageObject", ["url"] = asset.Url };
                    if (asset.Width is { } width) image["width"] = width;
                    if (asset.Height is { } height) image["height"] = height;
                    return image;

                case PropertyKind.Keyword or PropertyKind.Term:
                    var key = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
                    if (key is null || options.NameOf(key) is not { Length: > 0 } termName)
                        return options.Placeholders ? Placeholder(p, key) : null;
                    return ThingProperties.Contains(name) ? new JsonObject { ["@type"] = "Thing", ["name"] = termName } : termName;

                case PropertyKind.Lookup:
                    if (value.ValueKind != JsonValueKind.Object) return null;
                    var text = value.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()
                        : value.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString() : null;
                    return Named(name, text);

                case PropertyKind.RichText:
                    return value.ValueKind == JsonValueKind.String && PlainText(value.GetString()!) is { Length: > 0 } plain ? plain : null;

                case PropertyKind.Text:
                    return value.ValueKind == JsonValueKind.String ? Named(name, value.GetString()!.Trim()) : null;

                default:
                    return JsonNode.Parse(value.GetRawText());
            }
        }

        private static JsonNode? Named(string name, string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (PersonProperties.Contains(name)) return new JsonObject { ["@type"] = "Person", ["name"] = text };
            if (OrganizationProperties.Contains(name)) return new JsonObject { ["@type"] = "Organization", ["name"] = text };
            return text;
        }

        private IEnumerable<string> Texts(JsonElement content, FieldProperty p)
        {
            if (content.ValueKind != JsonValueKind.Object || !content.TryGetProperty(p.Key, out var value)) yield break;
            List<JsonElement> values = value.ValueKind == JsonValueKind.Array ? [.. value.EnumerateArray()] : [value];
            foreach (var v in values)
                if (v.ValueKind == JsonValueKind.String)
                {
                    var text = p.Kind == PropertyKind.RichText ? PlainText(v.GetString()!) : v.GetString()!.Trim();
                    if (text.Length > 0) yield return text;
                }
        }

        private static JsonNode Placeholder(FieldProperty p, string? id = null) =>
            JsonValue.Create(id is { Length: > 0 } ? $"‹{p.Label}: {id}›" : $"‹{p.Label}›");
    }

    /// <summary>Adds a value under a name: the first as it is, the next ones turning it into a list.</summary>
    private static void Add(JsonObject target, string name, JsonNode value)
    {
        switch (target[name])
        {
            case null: target[name] = value; break;
            case JsonArray list: list.Add(value); break;
            case { } single:
                target.Remove(name);
                target[name] = new JsonArray(single, value);
                break;
        }
    }

    /// <summary>
    /// Rich text as plain text: line breaks for paragraphs and breaks, tags removed, entities decoded, spaces collapsed.
    /// The consumer sanitizes the markup; this only reads it.
    /// </summary>
    public static string PlainText(string html)
    {
        var text = BlockEnd().Replace(html, "\n");
        text = Tag().Replace(text, "");
        text = WebUtility.HtmlDecode(text);
        var lines = text.Split('\n').Select(l => Spaces().Replace(l, " ").Trim()).Where(l => l.Length > 0);
        return string.Join("\n", lines);
    }

    [GeneratedRegex(@"<br\s*/?>|</(?:p|div|li|h[1-6]|blockquote|tr)\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnd();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
