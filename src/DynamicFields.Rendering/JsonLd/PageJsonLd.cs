using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.JsonLd;

/// <summary>
/// A post as schema.org JSON-LD, for its page's head: DynamicFields' <c>JsonLdBuilder</c> (the root's values under their
/// schema.org names; contents in reading order: images to <c>image</c>, videos to <c>video</c>, audio to <c>audio</c>,
/// galleries' media to <c>associatedMedia</c>, quotations to <c>citation</c>, editors' corrections and clarifications to
/// <c>correction</c> as <c>CorrectionComment</c>s, text to <c>articleBody</c> or <c>text</c>)
/// with what the SEO design adds (docs/displays.md, "schema.org and JSON-LD"; Module.Seo page-rules.md):
/// <list type="bullet">
/// <item>Concepts are typed objects in <c>about</c> and <c>mentions</c> (<c>{ @type, name, description, sameAs, url }</c>);
/// <c>keywords</c> stays a list of names; a section term is <c>articleSection</c> by name.</item>
/// <item>A child rule's <c>schemaProperty</c> says where its children go: <c>articleBody</c> / <c>text</c> take the
/// subtree's text; any other (<c>hasPart</c>, <c>mentions</c>, <c>citation</c>, ...) the child as an object
/// (<c>relatedLink</c>: its address).</item>
/// <item>The lead image lists the 16:9, 4:3 and 1:1 crops; every ImageObject carries its credit and license
/// (<c>creditText</c>, <c>creator</c>, <c>copyrightNotice</c>, <c>license</c>, <c>acquireLicensePage</c>) when known.</item>
/// <item>A review's rating is a <c>Rating</c>, its item a <c>Thing</c>; the publisher an <c>Organization</c>.</item>
/// <item>User values are never written (no user ids in public data).</item>
/// <item>A Reference value's posts (anywhere in the tree) go on the post under their relation (<c>mentions</c>,
/// <c>citation</c>, <c>isPartOf</c>) as <c>{ @type, @id, url, headline }</c>, from <see cref="RenderSources.Posts"/>.</item>
/// </list>
/// </summary>
public static class PageJsonLd
{
    public const string Context = "https://schema.org";

    private static readonly HashSet<string> ImageProperties = new(StringComparer.Ordinal) { "image", "logo", "photo", "primaryImageOfPage", "thumbnailUrl" };

    private static readonly HashSet<string> PersonProperties = new(StringComparer.Ordinal)
        { "author", "creator", "contributor", "editor", "spokenByCharacter", "actor", "director", "illustrator", "translator" };

    private static readonly HashSet<string> OrganizationProperties = new(StringComparer.Ordinal) { "publisher", "copyrightHolder", "sourceOrganization" };
    private static readonly HashSet<string> ThingProperties = new(StringComparer.Ordinal) { "about", "mentions", "itemReviewed" };
    private static readonly HashSet<string> TextProperties = new(StringComparer.Ordinal) { "text", "headline", "articleBody" };
    private static readonly HashSet<string> LinkProperties = new(StringComparer.Ordinal) { "relatedLink", "significantLink" };

    /// <summary>Types with <c>articleBody</c> (Article and its subtypes).</summary>
    private static readonly HashSet<string> Articles = new(StringComparer.Ordinal)
    {
        "Article", "NewsArticle", "AnalysisNewsArticle", "AskPublicNewsArticle", "BackgroundNewsArticle", "OpinionNewsArticle",
        "ReportageNewsArticle", "ReviewNewsArticle", "BlogPosting", "LiveBlogPosting", "SocialMediaPosting", "DiscussionForumPosting",
        "ScholarlyArticle", "TechArticle", "Report", "SatiricalArticle", "AdvertiserContentArticle"
    };

    private static readonly HashSet<string> Publishable = new(StringComparer.Ordinal) { "Review", "VideoObject", "WebPage", "CreativeWork" };

    public static bool IsArticle(string type) => Articles.Contains(type);

    public static JsonObject? Build(RenderContent root, IRenderCatalog catalog, RenderSources? sources = null, PageInfo? page = null,
        string? culture = null, bool placeholders = false)
    {
        if (catalog.Field(root.Field, root.FieldVersion) is not { } field) return null;
        root = Logic.RenderLogic.Apply(root, catalog);
        var walk = new Walk(catalog, sources ?? RenderSources.Empty, placeholders, field);
        page ??= new PageInfo();

        var ld = new JsonObject { ["@context"] = Context, ["@type"] = field.SchemaType };
        if (page.Url is { Length: > 0 } url)
        {
            ld["url"] = url;
            ld["mainEntityOfPage"] = new JsonObject { ["@type"] = "WebPage", ["@id"] = url };
        }
        walk.Values(ld, field, root.Content, root: true);
        if (culture is { Length: > 0 } && ld["inLanguage"] is null) ld["inLanguage"] = culture;
        if (page.Publisher is { } publisher && ld["publisher"] is null && (IsArticle(field.SchemaType) || Publishable.Contains(field.SchemaType)))
        {
            var org = new JsonObject { ["@type"] = "Organization", ["name"] = publisher.Name };
            if (publisher.Url is { } pu) org["url"] = pu;
            if (publisher.LogoUrl is { } logo)
            {
                var image = new JsonObject { ["@type"] = "ImageObject", ["url"] = logo };
                if (publisher.LogoWidth is { } w) image["width"] = w;
                if (publisher.LogoHeight is { } h) image["height"] = h;
                org["logo"] = image;
            }
            ld["publisher"] = org;
        }

        var bodyName = IsArticle(field.SchemaType) ? "articleBody" : "text";
        var texts = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        walk.Contents(ld, field, root.Children ?? [], bodyName, texts, depth: 2);
        foreach (var (name, body) in texts)
        {
            if (body.Count == 0) continue;
            if (ld[name] is JsonValue own && own.TryGetValue<string>(out var lead) && lead.Length > 0) body.Insert(0, lead);
            ld[name] = string.Join("\n\n", body);
        }
        // W9 P2: a post with no image of its own (nor in its contents) has its kind's fallback image, as the head's og:image.
        if (ld["image"] is null && field.SeoDefaults?.Image is { Length: > 0 } kindImage && walk.KindImage(kindImage) is { } fallback)
            ld["image"] = fallback;
        return ld;
    }

    private sealed class Walk(IRenderCatalog catalog, RenderSources sources, bool placeholders, RenderField rootField)
    {
        private int _nodes = 1;

        public void Contents(JsonObject ld, RenderField parent, IReadOnlyList<RenderContent> children, string textName,
            Dictionary<string, List<string>> texts, int depth)
        {
            if (depth > 12) return;
            foreach (var child in children)
            {
                if (child is null || ++_nodes > 500) continue;
                if (catalog.Field(child.Field, child.FieldVersion) is not { } field) continue;

                // Where the parent's child rule sends this child.
                var target = textName;
                if (parent.Children?.FirstOrDefault(c => c.FieldKey == child.Field)?.SchemaProperty is { Length: > 0 } sp)
                {
                    if (sp is "articleBody" or "text") target = IsArticle(rootField.SchemaType) ? "articleBody" : "text";
                    else
                    {
                        if (LinkProperties.Contains(sp))
                        {
                            if (LinkOf(child, field) is { } link) Add(ld, sp, JsonValue.Create(link));
                        }
                        else
                        {
                            var part = new JsonObject { ["@type"] = field.SchemaType };
                            Values(part, field, child.Content, contentFile: true);
                            Add(ld, sp, part);
                        }
                        continue;
                    }
                }

                switch (Role(field.SchemaType))
                {
                    case "image": AddMedia(ld, "image", field, child); break;
                    case "video": AddMedia(ld, "video", field, child); break;
                    case "audio": AddMedia(ld, "audio", field, child); break;
                    case "gallery":
                        foreach (var item in child.Children ?? [])
                            if (item is not null && catalog.Field(item.Field, item.FieldVersion) is { } itemField && Role(itemField.SchemaType) is "image" or "video" or "audio")
                                AddMedia(ld, "associatedMedia", itemField, item);
                        break;
                    case "quote":
                        var quote = new JsonObject { ["@type"] = field.SchemaType };
                        Values(quote, field, child.Content);
                        Add(ld, "citation", quote);
                        break;
                    case "correction":
                        // Proposal #20: the post's schema.org correction (an update is not one: dateModified says it changed).
                        if (Rendering.Values.Text(Rendering.Values.Get(child.Content,
                                field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Choice)?.Key)) == "update") break;
                        var note = new JsonObject { ["@type"] = "CorrectionComment" };
                        Values(note, field, child.Content);
                        if (note["text"] is not null || placeholders) Add(ld, "correction", note);
                        break;
                    default:
                        foreach (var p in field.Properties.Where(p => p.Kind == PropertyKind.Reference))
                            References(ld, p, child.Content);
                        if (!texts.TryGetValue(target, out var body)) texts[target] = body = [];
                        foreach (var p in field.Properties.Where(p => p.Kind != PropertyKind.User && p.SchemaProperty is { } s && TextProperties.Contains(s)))
                            foreach (var item in Rendering.Values.Items(Rendering.Values.Get(child.Content, p.Key)))
                                if (Rendering.Values.Text(item, p.Kind) is { Length: > 0 } text) body.Add(text);
                        Contents(ld, field, child.Children ?? [], target, texts, depth + 1);
                        break;
                }
            }
        }

        private string? LinkOf(RenderContent child, RenderField field) =>
            child.NodeId is { } id && sources.Links?.GetValueOrDefault(id) is { } link ? link
            : field.Properties.Where(p => p.Kind == PropertyKind.Url).Select(p => Rendering.Values.Text(Rendering.Values.Get(child.Content, p.Key)))
                .FirstOrDefault(u => u is { Length: > 0 });

        private static string Role(string type) =>
            type.EndsWith("ImageObject", StringComparison.Ordinal) || type == "Photograph" ? "image"
            : type == "VideoObject" ? "video"
            : type == "AudioObject" ? "audio"
            : type is "MediaGallery" or "ImageGallery" or "VideoGallery" ? "gallery"
            : type == "Quotation" ? "quote"
            : type == "CorrectionComment" ? "correction"
            : "text";

        private void AddMedia(JsonObject ld, string name, RenderField field, RenderContent node)
        {
            // MD3: a media content whose file was withdrawn is left out as a whole.
            if (field.Properties.Any(p => p.SchemaProperty == "contentUrl" && p.Kind == PropertyKind.Asset
                && WithdrawnAsset.Is(Rendering.Values.Get(node.Content, p.Key)))) return;
            var media = new JsonObject { ["@type"] = field.SchemaType };
            Values(media, field, node.Content, contentFile: true);
            if (media["contentUrl"] is null && !placeholders) return;
            Add(ld, name, media);
        }

        public void Values(JsonObject target, RenderField field, JsonElement content, bool contentFile = false, bool root = false)
        {
            var lead = root ? SeoRoles.LeadImageOf(field)?.Key : null;
            foreach (var p in field.Properties)
            {
                if (p.Kind == PropertyKind.Reference)
                {
                    References(target, p, content);
                    continue;
                }
                if (p.SchemaProperty is not { } name || p.Kind == PropertyKind.User) continue;
                var value = Rendering.Values.Get(content, p.Key);
                // MD3: a withdrawn file is left out (never a placeholder text, even in a preview).
                if (p.Kind == PropertyKind.Asset && WithdrawnAsset.Is(value)) continue;

                if (contentFile && name == "contentUrl" && p.Kind == PropertyKind.Asset)
                {
                    ContentFile(target, p, value);
                    continue;
                }
                if (p.Key == lead && LeadImage(value) is { Count: > 0 } crops)
                {
                    foreach (var crop in crops.OfType<JsonObject>()) Texts(crop, field, content, p.Key);
                    target[name] = crops.Count == 1 ? crops[0] : new JsonArray([.. crops]);
                    continue;
                }

                List<JsonNode> items = [.. Rendering.Values.Items(value).Where(i => !WithdrawnAsset.Is(i)).Select(i => Convert(p, name, i)).OfType<JsonNode>()];
                if (items.Count == 0)
                {
                    if (placeholders) Add(target, name, JsonValue.Create($"‹{p.Label}›"));
                    continue;
                }
                // An image value's own description and keywords go with its ImageObject.
                if (p.Kind == PropertyKind.Asset && !p.Multiple && ImageProperties.Contains(name) && items is [JsonObject picture])
                    Texts(picture, field, content, p.Key);
                if (target[name] is not null) foreach (var item in items) Add(target, name, item);
                else target[name] = p.Multiple ? new JsonArray([.. items]) : items[0];
            }
            // An image content's object is the image itself.
            if (contentFile && Role(field.SchemaType) == "image"
                && field.Properties.FirstOrDefault(p => p.Kind == PropertyKind.Asset && p.SchemaProperty == "contentUrl") is { } file)
                Texts(target, field, content, file.Key);
        }

        /// <summary>
        /// The image's description and keywords, from the values beside it (<see cref="ImageTexts"/>): the description,
        /// else the alternative text (what the picture shows), and the keywords' names. Nothing changes for an image that
        /// keeps neither of its own.
        /// </summary>
        private void Texts(JsonObject image, RenderField field, JsonElement content, string assetKey)
        {
            var keys = ImageTexts.Of(field, assetKey);
            if (!keys.HasOwn) return;
            string? Plain(string? key)
            {
                if (key is null || field.Property(key) is not { } p || Rendering.Values.Get(content, key) is not { ValueKind: JsonValueKind.String } v)
                    return null;
                var text = p.Kind == PropertyKind.RichText ? Rich.PlainText(v.GetString()!) : v.GetString()!.Trim();
                return text is { Length: > 0 } ? text : null;
            }

            if (keys.Description is not null && (Plain(keys.Description) ?? Plain(keys.Alt)) is { } description)
                image["description"] = description;

            if (keys.Keywords is not { } held || field.Property(held) is not { } keywords) return;
            List<string> words = [];
            foreach (var item in Rendering.Values.Items(Rendering.Values.Get(content, held)))
            {
                if (item.ValueKind != JsonValueKind.String || item.GetString()?.Trim() is not { Length: > 0 } word) continue;
                // Concept ids are numbers, so another value is a word the author typed and is its own name.
                if (keywords.Kind == PropertyKind.Keyword)
                    word = sources.Concept(word)?.Name is { Length: > 0 } concept ? concept : long.TryParse(word, out _) ? "" : word;
                if (word.Length > 0) words.Add(word);
            }
            if (words.Count == 0) image.Remove("keywords");
            else image["keywords"] = keywords.Multiple ? new JsonArray([.. words.Select(w => (JsonNode)w)]) : words[0];
        }

        /// <summary>
        /// A Reference value's posts under its relation: the host's post (type, absolute address, current headline), else
        /// a CreativeWork with the headline it was picked with.
        /// </summary>
        private void References(JsonObject target, RenderProperty p, JsonElement content)
        {
            var name = (p.Reference ?? new RenderReference()).SchemaName;
            var added = false;
            foreach (var item in Rendering.Values.Items(Rendering.Values.Get(content, p.Key)))
            {
                if (Rendering.Values.Key(item) is not { Length: > 0 } key) continue;
                var post = sources.Post(key);
                var headline = post?.Title is { Length: > 0 } title ? title : Rendering.Values.Text(item);
                var url = post?.Url is { Length: > 0 } u && Uri.TryCreate(u, UriKind.Absolute, out var abs) && abs.Scheme is "http" or "https" ? u : null;
                if (string.IsNullOrWhiteSpace(headline) && url is null) continue;
                var work = new JsonObject { ["@type"] = post?.Type is { Length: > 0 } type ? type : "CreativeWork" };
                if (url is not null)
                {
                    work["@id"] = url;
                    work["url"] = url;
                }
                if (!string.IsNullOrWhiteSpace(headline)) work["headline"] = headline.Trim();
                Add(target, name, work);
                added = true;
            }
            if (!added && placeholders) Add(target, name, JsonValue.Create($"‹{p.Label}›"));
        }

        /// <summary>The kind's fallback image (W9 P2): its crops like a lead image, else one ImageObject; null when Storage has no such image.</summary>
        public JsonNode? KindImage(string id)
        {
            if (LeadImage(System.Text.Json.JsonSerializer.SerializeToElement(id)) is { Count: > 0 } crops)
                return crops.Count == 1 ? crops[0] : new JsonArray([.. crops]);
            if (sources.Image(id) is not { Path.Length: > 0 } image || Original(image) is not { } original) return null;
            var obj = new JsonObject { ["@type"] = "ImageObject", ["url"] = original.Url, ["width"] = original.Width, ["height"] = original.Height };
            Credit(obj, image);
            return obj;
        }

        /// <summary>The lead image as the three Article crops (16:9, 4:3, 1:1) at 1200 px or more, when Storage serves them.</summary>
        private List<JsonNode>? LeadImage(JsonElement value)
        {
            if (sources.Image(Rendering.Values.Id(value)) is not { Path.Length: > 0 } image) return null;
            var list = new List<JsonNode>();
            foreach (var crop in Renditions.JsonLdCrops)
                if (Renditions.At(image, crop, 1200) is { } r)
                {
                    var obj = new JsonObject { ["@type"] = "ImageObject", ["url"] = r.Url, ["width"] = r.Size.Width, ["height"] = r.Size.Height };
                    Credit(obj, image);
                    list.Add(obj);
                }
            return list;
        }

        private void ContentFile(JsonObject media, RenderProperty p, JsonElement value)
        {
            var id = Rendering.Values.Id(value);
            var image = sources.Image(id);
            var original = image is null ? null : Original(image);
            var url = original?.Url ?? sources.File(id)?.Url;
            if (url is null)
            {
                if (placeholders) media["contentUrl"] = $"‹{p.Label}›";
                return;
            }
            media["contentUrl"] = url;
            if (image is not null)
            {
                media["url"] = url;
                media["width"] = original!.Value.Width;
                media["height"] = original.Value.Height;
                Credit(media, image);
            }
            else if (sources.File(id) is { } file)
            {
                if (file.Width is { } w) media["width"] = w;
                if (file.Height is { } h) media["height"] = h;
                if (file.ContentType is { Length: > 0 } type) media["encodingFormat"] = type;
            }
        }

        /// <summary>An image's address and size for JSON-LD: the host's URL (the file's size), else the largest whole-image rendition.</summary>
        private static (string Url, int Width, int Height)? Original(RenderImage image) =>
            image.Url is { } url ? (url, image.Width, image.Height)
            : Renditions.At(image, "original", 1920) is { } r ? (r.Url, r.Size.Width, r.Size.Height) : null;

        /// <summary>An ImageObject's credit and license, where the content didn't give them.</summary>
        private static void Credit(JsonObject obj, RenderImage image)
        {
            if (image.CreditText is { Length: > 0 } credit && obj["creditText"] is null) obj["creditText"] = credit;
            if (image.Creator is { Length: > 0 } creator && obj["creator"] is null) obj["creator"] = new JsonObject { ["@type"] = "Person", ["name"] = creator };
            if (image.CopyrightNotice is { Length: > 0 } notice && obj["copyrightNotice"] is null) obj["copyrightNotice"] = notice;
            if (image.License is { Length: > 0 } license && obj["license"] is null) obj["license"] = license;
            if (image.AcquireLicensePage is { Length: > 0 } page && obj["acquireLicensePage"] is null) obj["acquireLicensePage"] = page;
        }

        private JsonNode? Convert(RenderProperty p, string name, JsonElement value)
        {
            switch (p.Kind)
            {
                case PropertyKind.Asset:
                    var id = Rendering.Values.Id(value);
                    var image = sources.Image(id);
                    if (ImageProperties.Contains(name) && image is not null && Original(image) is { } o)
                    {
                        var obj = new JsonObject { ["@type"] = "ImageObject", ["url"] = o.Url, ["width"] = o.Width, ["height"] = o.Height };
                        Credit(obj, image);
                        return obj;
                    }
                    var fileUrl = image is not null ? Original(image)?.Url : sources.File(id)?.Url;
                    return fileUrl is null ? placeholders ? JsonValue.Create($"‹{p.Label}: {id}›") : null : JsonValue.Create(fileUrl);

                case PropertyKind.Keyword or PropertyKind.Term:
                    var key = Rendering.Values.Id(value);
                    if (sources.Named(p.Kind, key) is not { Name.Length: > 0 } concept)
                        return placeholders ? JsonValue.Create($"‹{p.Label}: {key}›") : null;
                    if (!ThingProperties.Contains(name)) return JsonValue.Create(concept.Name);
                    return Thing(concept);

                case PropertyKind.Lookup:
                    return Named(name, Rendering.Values.Text(value));

                case PropertyKind.RichText:
                    return value.ValueKind == JsonValueKind.String && Rich.PlainText(value.GetString()!) is { Length: > 0 } plain ? JsonValue.Create(plain) : null;

                case PropertyKind.Text:
                    return value.ValueKind == JsonValueKind.String ? Named(name, value.GetString()!.Trim()) : null;

                case PropertyKind.Integer or PropertyKind.Decimal when name == "reviewRating":
                    return new JsonObject { ["@type"] = "Rating", ["ratingValue"] = JsonNode.Parse(value.GetRawText()), ["bestRating"] = 5, ["worstRating"] = 1 };

                default:
                    return JsonNode.Parse(value.GetRawText());
            }
        }

        private JsonNode? Named(string name, string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            if (PersonProperties.Contains(name))
            {
                var person = new JsonObject { ["@type"] = "Person", ["name"] = text };
                if (name == "author" && sources.Authors?.GetValueOrDefault(text) is { } author)
                {
                    if (author.Url is { Length: > 0 } url) person["url"] = url;
                    if (author.JobTitle is { Length: > 0 } job) person["jobTitle"] = job;
                    if (author.SameAs is { Count: > 0 } sameAs) person["sameAs"] = new JsonArray([.. sameAs.Select(s => (JsonNode)JsonValue.Create(s)!)]);
                }
                return person;
            }
            if (OrganizationProperties.Contains(name)) return new JsonObject { ["@type"] = "Organization", ["name"] = text };
            if (ThingProperties.Contains(name)) return new JsonObject { ["@type"] = "Thing", ["name"] = text };
            return JsonValue.Create(text);
        }
    }

    /// <summary>A concept or term as a typed object: <c>{ @type, name, description, sameAs, url }</c> (<c>Thing</c> when untyped).</summary>
    public static JsonObject Thing(RenderConcept concept)
    {
        var thing = new JsonObject { ["@type"] = concept.Type ?? "Thing", ["name"] = concept.Name };
        if (concept.Description is { Length: > 0 } description) thing["description"] = description;
        if (concept.SameAs is { Count: > 0 } sameAs) thing["sameAs"] = new JsonArray([.. sameAs.Select(s => (JsonNode)JsonValue.Create(s)!)]);
        if (concept.Url is { Length: > 0 } url) thing["url"] = url;
        return thing;
    }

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
}
