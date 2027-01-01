using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Starters;

/// <summary>A starter display: the starter field it is for, its key, title per language and trees.</summary>
public sealed record StarterDisplay(string Field, string Key, IReadOnlyDictionary<string, string> Title, DisplayTrees Trees);

/// <summary>
/// The starter displays of the starter library (DynamicFields' <c>StarterFields</c>): the list displays <c>card</c>,
/// <c>teaser</c> and <c>list-item</c> (<see cref="StarterListDisplays"/>), <c>full</c> and the formats
/// (<see cref="StarterFormats"/>) for each post kind; <c>default</c> for each block; <c>default</c> and <c>full</c> for
/// <c>block.body</c> and <c>block.section</c>. The renderer uses one when the tenant has no display of that key and it
/// fits the field (every value it binds is there, with a kind its <c>as</c> fits); a tenant copies one to change it.
/// When nothing fits, the field's <see cref="Layout"/>.
/// </summary>
public static class StarterDisplays
{
    public static readonly string[] Posts =
        ["post.article", "post.news", "post.review", "post.blog", "post.video", "post.reportage", "post.photo-story", "post.recipe", "post.match-report", "post.other"];

    public static IReadOnlyList<StarterDisplay> All { get; } = Build();

    private static readonly Dictionary<(string, string), StarterDisplay> ByKey = All.ToDictionary(d => (d.Field, d.Key));

    /// <summary>The starter display of a field (by its key) that fits that field's version, as a resolved display; null when none.</summary>
    public static ResolvedDisplay? For(RenderField field, string key) =>
        ByKey.GetValueOrDefault((field.Key, key)) is { } starter && Fits(starter.Trees.Default, field)
            ? new ResolvedDisplay(key, 0, starter.Title, null, starter.Trees, Starter: true)
            : null;

    /// <summary>
    /// The starter layout of a field: a stack of its values in order, each as its kind's first <c>as</c> (the title as a
    /// heading), then its children. Values only for search and sharing (the <c>seo</c> group's own) and members are left out.
    /// In a list (<paramref name="children"/> false) the children are left out too: an item shows its own values only.
    /// </summary>
    public static DisplayNode Layout(RenderField field, bool children = true)
    {
        var title = Rendering.SeoRoles.TitleOf(field)?.Key;
        var nodes = field.Properties
            .Where(p => !(p.Group == "seo" && p.SchemaProperty is null) && p.Kind != PropertyKind.User)
            .Select((p, i) => new DisplayNode
            {
                Kind = Rendering.NodeKinds.Value, Id = $"v{i}", Property = p.Key,
                As = p.Key == title ? "heading" : Rendering.NodeKinds.AsFor[p.Kind][0]
            })
            .ToList();
        if (children && field.IsContainer) nodes.Add(new DisplayNode { Kind = Rendering.NodeKinds.Children, Id = "children" });
        return new DisplayNode { Kind = Rendering.NodeKinds.Stack, Id = "starter", Nodes = nodes };
    }

    /// <summary>
    /// The starter layout of a field in a list: its values only (no children), in a link to the post's page, so an item
    /// of a kind without the list's display still leads to its post.
    /// </summary>
    public static DisplayNode ListLayout(RenderField field) => new()
    {
        Kind = Rendering.NodeKinds.Link, Id = "starter-link", Nodes = [Layout(field, children: false)]
    };

    /// <summary>Whether every value a tree binds is the field's, with a fitting <c>as</c>.</summary>
    internal static bool Fits(DisplayNode node, RenderField field)
    {
        if (node.Property is { } key && node.Kind != Rendering.NodeKinds.Link)
        {
            if (field.Property(key) is not { } p) return false;
            if (node.Kind == Rendering.NodeKinds.Value && node.As is { } a && !Rendering.NodeKinds.AsFor[p.Kind].Contains(a)) return false;
        }
        return (node.Nodes ?? []).All(n => Fits(n, field));
    }

    // ---- The library ----

    private static IReadOnlyDictionary<string, string> T(string en, string ar) => new Dictionary<string, string> { ["en"] = en, ["ar"] = ar };

    private static JsonElement J(object value) => JsonSerializer.SerializeToElement(value);

    private static DisplayNode V(string id, string property, string shownAs, object? options = null, object? tokens = null, string? ifHas = null) => new()
    {
        Kind = Rendering.NodeKinds.Value, Id = id, Property = property, As = shownAs,
        Options = options is null ? null : J(options),
        Tokens = tokens is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(tokens)),
        If = ifHas is null ? null : new DisplayCondition { HasValue = ifHas }
    };

    private static DisplayNode L(string kind, string id, object? tokens, params DisplayNode[] nodes) => new()
    {
        Kind = kind, Id = id, Nodes = nodes,
        Tokens = tokens is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(tokens))
    };

    private static DisplayNode Children(string id, object? displays = null, string? @default = null) => new()
    {
        Kind = Rendering.NodeKinds.Children, Id = id, Default = @default,
        Displays = displays is null ? null : JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(displays))
    };

    private static IReadOnlyList<StarterDisplay> Build()
    {
        var all = new List<StarterDisplay>();
        foreach (var post in Posts) all.AddRange(PostDisplays(post));
        all.AddRange(BlockDisplays());
        return all;
    }

    private static IEnumerable<StarterDisplay> PostDisplays(string post)
    {
        var video = post == "post.video";
        const string section = "section"; // articleSection, or a video's genre: keyed "section" in both
        var dated = post is "post.news" or "post.reportage";
        var review = post == "post.review";

        var head = new List<DisplayNode>
        {
            V("section", section, "chips", tokens: new { tone = "accent", size = "sm" }, ifHas: section),
        };
        if (dated) head.Add(V("dateline", "dateline", "text", tokens: new { tone = "muted", size = "sm" }, ifHas: "dateline"));
        head.Add(V("title", "headline", "heading", tokens: new { size = "xl" }));
        head.Add(V("summary", "description", "text", tokens: new { size = "lg", tone = "muted" }));
        head.Add(L(Rendering.NodeKinds.Row, "meta", new { spacing = "sm", tone = "muted", size = "sm" },
            V("byline", "author", "text"),
            V("published", "datePublished", "date", new { format = "long" }),
            V("modified", "dateModified", "date", new { format = "long" }, ifHas: "dateModified")));

        var main = new List<DisplayNode>();
        if (review)
            main.Add(L(Rendering.NodeKinds.Row, "verdict", new { spacing = "sm" },
                V("item", "itemReviewed", "badge"),
                V("rating", "reviewRating", "rating", new { max = 5 }, ifHas: "reviewRating")));
        if (video)
        {
            main.Add(V("lead", "image", "image", new { aspect = "16:9" }, new { width = "wide" }));
            main.Add(V("video", "video", "video-player", tokens: new { width = "wide" }, ifHas: "video"));
            main.Add(V("player", "embedUrl", "embed", ifHas: "embedUrl"));
        }
        else main.Add(V("lead", "image", "image", new { aspect = "16:9" }, new { width = "wide" }));
        if (post == "post.recipe") main.AddRange(RecipeNodes());
        main.Add(Children("body", @default: "default"));
        if (video) main.Add(V("transcript", "transcript", "rich", ifHas: "transcript"));
        main.Add(V("keywords", "keywords", "tags", ifHas: "keywords"));

        var full = L(Rendering.NodeKinds.Stack, "page", new { spacing = "md" }, [.. head, .. main]);
        yield return new(post, "full", T("Full", "كاملة"), new DisplayTrees(full));

        foreach (var format in FormatDisplays(post, head, main)) yield return format;

        foreach (var list in ListDisplays(section)) yield return new(post, list.Key, StarterListDisplays.Find(list.Key)!.Title, new DisplayTrees(list.Tree));
    }

    /// <summary>
    /// A recipe's own values on its page: the servings and cuisine, the ingredients and the steps. The times are stored
    /// as ISO 8601 durations, which mean nothing to a reader, so they go to search engines only.
    /// </summary>
    private static IEnumerable<DisplayNode> RecipeNodes()
    {
        yield return L(Rendering.NodeKinds.Row, "servings", new { spacing = "sm", size = "sm", tone = "muted" },
            Words("servings-label", "Servings:", "الحصص:"),
            V("yield", "recipeYield", "text")) with { If = new DisplayCondition { HasValue = "recipeYield" } };
        yield return V("cuisine", "recipeCuisine", "badge", ifHas: "recipeCuisine");
        yield return Words("ingredients-label", "Ingredients", "المكوّنات", tokens: new { weight = "bold" });
        yield return V("ingredients", "recipeIngredient", "list");
        yield return Words("instructions-label", "Instructions", "طريقة التحضير", tokens: new { weight = "bold" });
        yield return V("instructions", "recipeInstructions", "rich");
    }

    /// <summary>
    /// The list displays of a post kind (<see cref="StarterListDisplays"/>): a link to the post holding the lead image in a
    /// ratio crop, the title (a heading at the list's level), the summary cut to a few lines and the date. Dates are never
    /// relative here: lists are cached.
    /// </summary>
    private static IEnumerable<(string Key, DisplayNode Tree)> ListDisplays(string section)
    {
        yield return (StarterListDisplays.Card, L(Rendering.NodeKinds.Link, "card", null,
            L(Rendering.NodeKinds.Stack, "card-body", new { spacing = "sm" },
                V("image", "image", "image", new { aspect = "16:9" }),
                V("section", section, "chips", tokens: new { size = "sm", tone = "accent" }, ifHas: section),
                V("title", "headline", "heading", tokens: new { size = "md" }),
                V("summary", "description", "text", new { lines = 2 }, new { tone = "muted" }, ifHas: "description"),
                V("published", "datePublished", "date", new { format = "short" }, new { size = "sm", tone = "muted" }))));

        yield return (StarterListDisplays.Teaser, L(Rendering.NodeKinds.Link, "teaser", null,
            L(Rendering.NodeKinds.Media, "teaser-body", new { spacing = "md" },
                V("image", "image", "image", new { aspect = "1:1", sizes = "(min-width: 640px) 240px, 33vw" }),
                L(Rendering.NodeKinds.Stack, "teaser-text", new { spacing = "sm" },
                    V("title", "headline", "heading", tokens: new { size = "md" }),
                    V("summary", "description", "text", new { lines = 3 }, ifHas: "description"),
                    V("published", "datePublished", "date", new { format = "short" }, new { size = "sm", tone = "muted" })))));

        yield return (StarterListDisplays.ListItem, L(Rendering.NodeKinds.Link, "list-item", null,
            L(Rendering.NodeKinds.Media, "list-item-body", new { spacing = "sm" },
                V("image", "image", "image", new { aspect = "1:1", sizes = "96px" }),
                L(Rendering.NodeKinds.Stack, "list-item-text", new { spacing = "none" },
                    V("title", "headline", "heading", tokens: new { size = "sm" }),
                    V("summary", "description", "text", new { lines = 1 }, new { size = "sm", tone = "muted" }, ifHas: "description"),
                    V("published", "datePublished", "date", new { format = "short" }, new { size = "sm", tone = "muted" })))));
    }

    /// <summary>
    /// The starter formats of a post kind (<see cref="StarterFormats"/>): the same values as <c>full</c>, arranged for a
    /// way of reading. Text keeps the post's order; only emphasis, the place of the head and media, and the body's
    /// media order change, so every format is the same page for search engines.
    /// </summary>
    private static IEnumerable<StarterDisplay> FormatDisplays(string post, IReadOnlyList<DisplayNode> head, IReadOnlyList<DisplayNode> main)
    {
        DisplayNode Body(string bodyDisplay) => Children("body", new Dictionary<string, string> { ["block.body"] = bodyDisplay }, "default");
        IEnumerable<DisplayNode> Main(Func<DisplayNode, DisplayNode?> map) => main.Select(map).OfType<DisplayNode>();

        // Visual: the lead image first and edge to edge, then the head; inside the body, galleries, videos and images first.
        var visualLead = V("lead", "image", "image", new { aspect = "16:9" }, new { width = "full" });
        var visual = L(Rendering.NodeKinds.Stack, "page", new { spacing = "md" },
        [
            visualLead, .. head,
            .. Main(n => n.Id switch { "lead" => null, "body" => Body(StarterFormats.VisualBody), _ => n })
        ]);
        yield return new(post, StarterFormats.Visual, StarterFormats.Find(StarterFormats.Visual)!.Title, new DisplayTrees(visual));

        // Skim: the summary large and the keywords next to it, a smaller lead image, then the body.
        var skimHead = head.Select(n => n.Id == "summary"
            ? V("summary", "description", "text", tokens: new { size = "xl" })
            : n).ToList();
        skimHead.Add(V("keywords", "keywords", "chips", ifHas: "keywords"));
        var skim = L(Rendering.NodeKinds.Stack, "page", new { spacing = "sm" },
        [
            .. skimHead,
            .. Main(n => n.Id switch
            {
                "lead" => V("lead", "image", "image", new { aspect = "4:3" }, new { width = "content" }),
                "keywords" => null,
                _ => n
            })
        ]);
        yield return new(post, StarterFormats.Skim, StarterFormats.Find(StarterFormats.Skim)!.Title, new DisplayTrees(skim));

        // Long read: one reading column, a large title, the lead image wide, more air between the body's parts.
        var longHead = head.Select(n => n.Id == "title" ? V("title", "headline", "heading", tokens: new { size = "xl" }) : n);
        var longRead = L(Rendering.NodeKinds.Stack, "page", new { spacing = "lg", width = "content" },
        [
            .. longHead,
            .. Main(n => n.Id == "lead" ? V("lead", "image", "image", new { aspect = "16:9" }, new { width = "wide" }) : n)
        ]);
        yield return new(post, StarterFormats.LongRead, StarterFormats.Find(StarterFormats.LongRead)!.Title, new DisplayTrees(longRead));

        // Listen: the head, the body with its audio first, then a square lead image.
        var listen = L(Rendering.NodeKinds.Stack, "page", new { spacing = "md" },
        [
            .. head,
            .. Main(n => n.Id switch { "lead" => null, "body" => Body(StarterFormats.ListenBody), _ => n }),
            V("lead", "image", "image", new { aspect = "1:1" }, new { width = "half" })
        ]);
        yield return new(post, StarterFormats.Listen, StarterFormats.Find(StarterFormats.Listen)!.Title, new DisplayTrees(listen));
    }

    private static IEnumerable<StarterDisplay> BlockDisplays()
    {
        var d = T("Default", "افتراضي");
        yield return new("block.heading", "default", d, new(V("text", "text", "heading")));
        yield return new("block.text", "default", d, new(V("text", "text", "text")));
        yield return new("block.paragraph", "default", d, new(V("text", "text", "rich")));
        yield return new("block.quote", "default", d, new(L(Rendering.NodeKinds.Stack, "quote", new { spacing = "sm" },
            V("text", "text", "text", tokens: new { size = "lg" }),
            V("said-by", "saidBy", "text", tokens: new { tone = "muted" }, ifHas: "saidBy"),
            V("source", "source", "link", ifHas: "source"))));
        yield return new("block.image", "default", d, new(L(Rendering.NodeKinds.Stack, "figure", new { spacing = "sm" },
            V("image", "image", "image"),
            V("caption", "caption", "text", tokens: new { size = "sm" }, ifHas: "caption"),
            V("credit", "credit", "badge", tokens: new { tone = "muted" }, ifHas: "credit"))));
        yield return new("block.video", "default", d, new(L(Rendering.NodeKinds.Stack, "video-block", new { spacing = "sm" },
            V("title", "title", "heading"),
            V("video", "video", "video-player"),
            V("description", "description", "text", tokens: new { tone = "muted" }))));
        yield return new("block.audio", "default", d, new(L(Rendering.NodeKinds.Stack, "audio-block", new { spacing = "sm" },
            V("title", "title", "heading"),
            V("audio", "audio", "audio"),
            V("description", "description", "text", ifHas: "description"))));
        yield return new("block.gallery", "default", d, new(L(Rendering.NodeKinds.Stack, "gallery", new { spacing = "sm" },
            V("title", "title", "heading", ifHas: "title"),
            V("description", "description", "text", ifHas: "description"),
            L(Rendering.NodeKinds.Grid, "images", new { columns = "3", spacing = "sm" },
                Children("image-list", new Dictionary<string, string> { ["block.image"] = "default" })))));

        yield return new("block.embed", "default", d, new(L(Rendering.NodeKinds.Stack, "embed", new { spacing = "sm" },
            V("url", "url", "embed"),
            V("caption", "caption", "text", tokens: new { size = "sm", tone = "muted" }, ifHas: "caption"))));

        // Proposal #20: the factbox (an aside named by its title, the facts as a list) and the correction note (its kind's
        // label, its date, its text). The labels are the display's own texts, per language: a choice is stored as its key.
        yield return new("block.factbox", "default", d, new(L(Rendering.NodeKinds.Stack, "factbox", new { spacing = "sm" },
            V("title", "title", "heading", tokens: new { size = "md" }),
            V("items", "items", "list"),
            L(Rendering.NodeKinds.Row, "source-line", new { spacing = "sm", size = "sm", tone = "muted" },
                Words("source-label", "Source:", "المصدر:"),
                V("source", "source", "text")) with { If = new DisplayCondition { HasValue = "source" } })));

        yield return new("block.correction", "default", d, new(L(Rendering.NodeKinds.Stack, "correction", new { spacing = "sm" },
            L(Rendering.NodeKinds.Row, "correction-head", new { spacing = "sm", size = "sm" },
                Words("label-correction", "Correction", "تصحيح", "kind", "correction", new { weight = "bold" }),
                Words("label-update", "Update", "تحديث", "kind", "update", new { weight = "bold" }),
                Words("label-clarification", "Clarification", "توضيح", "kind", "clarification", new { weight = "bold" }),
                V("date", "date", "date", new { format = "long" }, new { tone = "muted" })),
            V("text", "text", "text"))));

        foreach (var key in (string[])["default", "full"])
        {
            var title = key == "full" ? T("Full", "كاملة") : d;
            yield return new("block.section", key, title, new(L(Rendering.NodeKinds.Stack, "section", new { spacing = "md" },
                V("heading", "heading", "heading"),
                Children("contents", @default: "default"))));
            yield return new("block.body", key, title, new(L(Rendering.NodeKinds.Stack, "body", new { spacing = "md" },
                Children("contents", @default: "default"))));
        }

        // The bodies of the Visual and Listen formats: the same contents, media (or audio) first.
        yield return new("block.body", StarterFormats.VisualBody, T("Media first", "الوسائط أولًا"), new(L(Rendering.NodeKinds.Stack, "body", new { spacing = "md" },
            First("contents", "block.gallery", "block.video", "block.image"))));
        yield return new("block.body", StarterFormats.ListenBody, T("Audio first", "الصوت أولًا"), new(L(Rendering.NodeKinds.Stack, "body", new { spacing = "md" },
            First("contents", "block.audio"))));
    }

    /// <summary>Words of the display itself, per language; shown only when <paramref name="key"/> equals <paramref name="value"/>, if given.</summary>
    private static DisplayNode Words(string id, string en, string ar, string? key = null, string? value = null, object? tokens = null) => new()
    {
        Kind = Rendering.NodeKinds.Text, Id = id, Text = T(en, ar),
        Tokens = tokens is null ? null : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(tokens)),
        If = key is null ? null : new DisplayCondition { EqualTo = new Dictionary<string, JsonElement> { [key] = J(value!) } }
    };

    private static DisplayNode First(string id, params string[] fields) => new()
    {
        Kind = Rendering.NodeKinds.Children, Id = id, Default = "default", First = fields
    };

}
