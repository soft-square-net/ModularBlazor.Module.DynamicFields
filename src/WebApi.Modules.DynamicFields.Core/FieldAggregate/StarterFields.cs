using static soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.SchemaOrgCatalog;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>A field of the starter library: its key and the draft it starts with.</summary>
public sealed record StarterField(string Key, FieldDraft Draft);

/// <summary>
/// The starter library: ready-made blocks (heading, text, paragraph, quote, image, video, audio, gallery, embed, factbox,
/// correction), the two
/// containers of a post's body (<c>block.section</c> and <c>block.body</c>, which hold blocks and sections) and posts
/// (article, news, review, blog post, video, reportage, photo story, recipe, other) built on the schema.org catalog, with the
/// values search engines ask for marked required. A post holds exactly one <c>block.body</c> (<see cref="BodyRule"/>:
/// <c>articleBody</c> in an Article, <c>text</c> in a Review or a VideoObject); its lead (the main image) and related
/// posts are its own values. Every post also has <c>staffAuthors</c>, the members who wrote it (a
/// User value, optional, beside the <c>author</c> byline). Each post has its static URL (<see cref="FieldDraft.UrlPrefix"/>):
/// <c>articles</c>, <c>news</c>, <c>reviews</c>, <c>blog</c>, <c>videos</c>, <c>reportage</c>, <c>photo-stories</c>,
/// <c>recipes</c>, <c>posts</c>. Every post has the SEO values Module.Seo reads (<c>seoTitle</c>, the Open Graph and X sets, <c>noindex</c>,
/// <c>canonical</c>, ...) in its <c>seo</c> group, and <c>imageAlt</c>, the main image's alternative text. A tenant installs them on demand; they then are ordinary fields it can change and publish
/// again. Listed children first, so installing in this order can publish each field right away.
/// </summary>
public static class StarterFields
{
    private static FieldProperty P(string schemaProperty, bool required = false) => ToFieldProperty(schemaProperty, required);

    /// <summary>A value keyed differently from its schema.org property (an image block's "image" is its contentUrl).</summary>
    private static FieldProperty P(string key, string schemaProperty, string label, bool required = false, string? help = null, int? maxLength = null) =>
        ToFieldProperty(schemaProperty, required) with
        {
            Key = key,
            Label = label,
            HelpText = help ?? Properties[schemaProperty].Description,
            MaxLength = maxLength ?? Properties[schemaProperty].MaxLength
        };

    private static readonly string[] Blocks =
        ["block.heading", "block.text", "block.paragraph", "block.quote", "block.image", "block.video", "block.audio", "block.gallery", Embed, Factbox, Correction];

    /// <summary>The keys a post's body holds: the blocks and <c>block.section</c>.</summary>
    public static IReadOnlyList<string> BodyContentKeys { get; } = [.. Blocks, Section];

    /// <summary>The post kinds of the starter library (those that can be a post's root).</summary>
    public static IReadOnlyList<string> PostKinds { get; } =
        ["post.article", "post.news", "post.review", "post.blog", "post.video", "post.reportage", "post.photo-story", Recipe, MatchReport, "post.other"];

    /// <summary>
    /// The block that shows other posts through their list displays (<c>card</c>, <c>teaser</c>, <c>list-item</c>) on a
    /// page. No body holds it until the tenant adds it to its copy's child rules. Its values have no schema.org property,
    /// so JSON-LD leaves them out. ContentDesigner draws it with the posts' HTML from Content's public lists.
    /// </summary>
    public const string PostList = "block.posts";

    /// <summary>
    /// The listing block: one property listing of the Real Estate module (the item of its <c>realestate.listings</c> lookup:
    /// the listing id and its title when it was picked), shown as a card in the post, with a switch to leave the price out.
    /// No body holds it until the tenant adds it to its copy's child rules; installing the starters changes no body. Its
    /// values have no schema.org property, so JSON-LD leaves them out. ContentDesigner draws it with the card Real Estate
    /// serves for a listing on the market, and nothing once the listing has left it.
    /// </summary>
    public const string Listing = "block.listing";

    /// <summary>
    /// The embed block (research #19): a tweet, a YouTube video, an Instagram post or a Facebook video, by its address
    /// (<see cref="PropertyKind.Embed"/>; the tenant's allowed providers only), with a caption. Pages show a consent
    /// placeholder until the reader asks for the provider's content; AMP pages the provider's AMP component. Not a
    /// schema.org value of the post: JSON-LD leaves it out.
    /// </summary>
    public const string Embed = "block.embed";

    /// <summary>
    /// The factbox (proposal #20): a titled box of key facts beside the story (schema.org <c>WPSideBar</c>), one short
    /// text per fact, with an optional source. Pages show it as an <c>aside</c> named by its title. Its facts repeat the
    /// story, so JSON-LD adds nothing for it (no value maps to the article's text).
    /// </summary>
    public const string Factbox = "block.factbox";

    /// <summary>
    /// The correction (proposal #20): an editor's note on the post, a correction, an update or a clarification
    /// (<see cref="CorrectionKinds"/>, picked, never typed), with its text and date. Pages show it as a marked note
    /// (<c>aside role="note"</c>). JSON-LD puts corrections and clarifications on the post as schema.org
    /// <c>correction</c> (<c>CorrectionComment</c> with <c>text</c> and <c>datePublished</c>); an update is not a
    /// correction, so it is left out (the post's <c>dateModified</c> says it changed).
    /// </summary>
    public const string Correction = "block.correction";

    /// <summary>What a correction note is, in the order the picker offers them.</summary>
    public static IReadOnlyList<string> CorrectionKinds { get; } = ["correction", "update", "clarification"];

    /// <summary>
    /// The recipe post kind (schema.org <c>Recipe</c>). It is newer than the one body, so <c>BodyUpgrade</c> leaves a
    /// field of this key alone: one that holds blocks at its root is the tenant's own.
    /// </summary>
    public const string Recipe = "post.recipe";

    /// <summary>
    /// The match report post kind: a news report on one match of a tournament (Module.Tournament links such a post from the match,
    /// and sends the writer to Content to make it). It is newer than the one body, so <c>BodyUpgrade</c> leaves a field of this
    /// key alone, as for the recipe.
    /// </summary>
    public const string MatchReport = "post.match-report";

    /// <summary>The body's key.</summary>
    public const string Body = "block.body";

    /// <summary>The section's key.</summary>
    public const string Section = "block.section";

    /// <summary>What a body or a section holds: any block, and sections (a section may hold sections).</summary>
    private static IReadOnlyList<ChildRule> BlocksAndSections => [.. BodyContentKeys.Select(b => new ChildRule(b))];

    /// <summary>
    /// The child rule of a post's body: exactly one <c>block.body</c>, published as <c>articleBody</c> when the post's
    /// schema.org type is an Article (or one of its subtypes), else as <c>text</c>.
    /// </summary>
    public static ChildRule BodyRule(string schemaType) =>
        new(Body, 1, 1, SchemaOrgCatalog.PathOf(schemaType).Contains("Article") ? "articleBody" : "text");

    /// <summary>A post kind's children: its one body (lead and related values are the post's own values).</summary>
    private static IReadOnlyList<ChildRule> OneBody(string schemaType) => [BodyRule(schemaType)];

    /// <summary>
    /// A post's SEO values, in its <c>seo</c> group (Module.Seo's design, "A post's SEO values"): an SEO title for
    /// <c>&lt;title&gt;</c>, two optional social sets (Open Graph and X) that fall back to the SEO values, <c>noindex</c>, a
    /// canonical address, keyword links (on unless turned off, and the concepts not to link), cornerstone, and the related
    /// posts pinned or hidden. None is a schema.org property, so JSON-LD leaves them out; ids are not translated.
    /// </summary>
    private static IReadOnlyList<FieldProperty> SeoValues { get; } =
    [
        Seo("seoTitle", "SEO title", PropertyKind.Text, "The page's <title> and og:title instead of the headline.", maxLength: 120),
        Seo("ogTitle", "Open Graph title", PropertyKind.Text, "The title Facebook, LinkedIn, WhatsApp and Telegram show; the SEO title when empty.", maxLength: 120),
        Seo("ogDescription", "Open Graph description", PropertyKind.Text, "The description they show; the summary when empty.", maxLength: 300),
        Seo("ogImage", "Open Graph image", PropertyKind.Asset, "The image they show; the main image when empty.") with { Accept = ["image/*"] },
        Seo("xTitle", "X title", PropertyKind.Text, "The title X shows; the Open Graph title when empty.", maxLength: 120),
        Seo("xDescription", "X description", PropertyKind.Text, "The description X shows; the Open Graph description when empty.", maxLength: 300),
        Seo("xImage", "X image", PropertyKind.Asset, "The image X shows; the Open Graph image when empty.") with { Accept = ["image/*"] },
        Seo("noindex", "Hide from search engines", PropertyKind.Boolean, "Adds robots noindex and leaves the post out of sitemaps."),
        Seo("canonical", "Canonical address", PropertyKind.Url, "Only when the post copies another page: that page's address."),
        Seo("keywordLinks", "Keyword links", PropertyKind.Boolean, "Links the post's keywords where they appear in the body; on unless turned off."),
        Seo("keywordLinkExceptions", "Keywords not to link", PropertyKind.Text, "Concepts (ids) never linked in this post.", maxLength: 128) with { Multiple = true, Translatable = false },
        Seo("cornerstone", "Cornerstone", PropertyKind.Boolean, "The main post about its concepts; other posts about them should link here."),
        Seo("relatedPinned", "Related posts pinned", PropertyKind.Text, "Posts (ids) always shown first among the related posts.", maxLength: 128) with { Multiple = true, Translatable = false },
        Seo("relatedHidden", "Related posts hidden", PropertyKind.Text, "Posts (ids) never shown among the related posts.", maxLength: 128) with { Multiple = true, Translatable = false }
    ];

    private static FieldProperty Seo(string key, string label, PropertyKind kind, string help, int? maxLength = null) =>
        new(key, label, kind, HelpText: help, MaxLength: maxLength, Group: "seo");

    /// <summary>
    /// A post's value groups: the story itself, and what the SEO section looks after (routed to it apart). Values without
    /// a group are in the first, <c>main</c>.
    /// </summary>
    private static IReadOnlyList<PropertyGroup> PostGroups { get; } =
    [
        new("main", "Story", "The headline, the main image, who wrote it and when."),
        new("seo", "Search and sharing", "The summary and keywords search engines and link previews show.")
    ];

    /// <summary>
    /// The newsroom's own people who wrote a post, picked with the user picker (ids, shown by name). Beside the
    /// <c>author</c> byline (text, as published), not instead of it; not a schema.org property, so JSON-LD leaves it out.
    /// </summary>
    private static FieldProperty StaffAuthors { get; } = new("staffAuthors", "Staff authors", PropertyKind.User, Multiple: true,
        HelpText: "Members of the organization who wrote it; the byline above is what readers see.");

    private static IReadOnlyList<FieldProperty> PostValues(params FieldProperty[] extra) =>
    [
        P("headline", required: true),
        P("description", "description", "Summary", required: true,
          help: "One or two sentences; search results and link previews show it.", maxLength: 300) with { Group = "seo" },
        P("image", "image", "Main image", required: true, help: "Shown in previews and search results; at least 1200 pixels wide."),
        new FieldProperty("imageAlt", "Main image alternative text", PropertyKind.Text,
            HelpText: "What the main image shows, for people who cannot see it and for search engines.", MaxLength: 250),
        P("author", required: true),
        StaffAuthors,
        P("datePublished", required: true),
        P("dateModified"),
        P("section", "articleSection", "Section"),
        P("keywords") with { Group = "seo" },
        P("about"),
        .. extra,
        .. SeoValues
    ];

    /// <summary>
    /// A news post's values: every post's, but the main image is optional and the headline has no length limit. The
    /// tenant's SEO policy (Module.Seo) owns those limits (a lead image, the headline's width, 110 characters for Google
    /// News) and decides whether each warns or blocks publishing; the SEO panel explains it. Author and the publishing
    /// date stay required: no SEO rule covers them.
    /// </summary>
    private static IReadOnlyList<FieldProperty> NewsValues(params FieldProperty[] extra) =>
    [
        .. PostValues(extra).Select(p => p.Key switch
        {
            "headline" => p with { MaxLength = null,
                HelpText = "The title as shown to readers. Its length is checked by the SEO policy." },
            "image" => p with { Required = false,
                HelpText = "Shown in previews and search results; at least 1200 pixels wide. The SEO policy says whether a post needs one." },
            _ => p
        })
    ];

    /// <summary>The ad breaks the video editor saves beside a video (MudTail's <c>mudtail-ad-plan</c> JSON).</summary>
    private static FieldProperty AdPlan() => new("adPlan", "Ad breaks", PropertyKind.Text,
        HelpText: "Where ads play in the video; edited with the video editor.");

    /// <summary>
    /// A video post's values. They keep the keys every post has, published as what a VideoObject calls them: the headline
    /// is its name, the main image its thumbnail, the publishing date its upload date (Google requires all three) and the
    /// section its genre. The video is a file or a player address; neither is required, as authors have one or the other.
    /// </summary>
    private static IReadOnlyList<FieldProperty> VideoValues() =>
    [
        .. PostValues().Select(p => p.Key switch
        {
            "headline" => p with { SchemaProperty = "name" },
            "image" => p with { SchemaProperty = "thumbnailUrl", Label = "Thumbnail",
                HelpText = "Shown in previews and search results; Google requires it for videos." },
            "datePublished" => p with { SchemaProperty = "uploadDate",
                HelpText = "When the video was first published; Google requires it." },
            "section" => p with { SchemaProperty = "genre" },
            _ => p
        }),
        P("video", "contentUrl", "Video", help: "The video file.") with { Accept = AcceptFor("VideoObject", "contentUrl") },
        P("embedUrl"),
        P("duration"),
        AdPlan(),
        P("transcript")
    ];

    /// <summary>
    /// A recipe's values: every post's, published as what a Recipe calls them (the headline is its name, the section its
    /// genre), then the times, the servings, the ingredients and the steps. Name and image are what Google requires; the
    /// ingredients and the steps are required too, as there is no recipe without them.
    /// </summary>
    private static IReadOnlyList<FieldProperty> RecipeValues() =>
    [
        .. PostValues().Select(p => p.Key switch
        {
            "headline" => p with { SchemaProperty = "name" },
            "section" => p with { SchemaProperty = "genre" },
            _ => p
        }),
        P("prepTime"),
        P("cookTime"),
        P("totalTime"),
        P("recipeYield"),
        P("recipeCategory"),
        P("recipeCuisine"),
        P("recipeIngredient", required: true),
        P("recipeInstructions", required: true)
    ];

    public static IReadOnlyList<StarterField> All { get; } =
    [
        new("block.heading", new FieldDraft("Heading", "WebPageElement", false,
            [P("text", "headline", "Heading", required: true, help: "A short title for the part that follows.", maxLength: 200)],
            [StylePresets.Level, StylePresets.Align], [],
            "A heading that starts a part of a post.")),

        new("block.text", new FieldDraft("Text", "WebPageElement", false,
            [P("text", "text", "Text", required: true, help: "One line of plain text.", maxLength: 500) with { Kind = PropertyKind.Text }],
            [StylePresets.Align, StylePresets.Size, StylePresets.Tone], [],
            "A line of plain text: a kicker, a note, a call to action.")),

        new("block.paragraph", new FieldDraft("Paragraph", "WebPageElement", false,
            [P("text", "text", "Paragraph", required: true, help: "Formatted text.")],
            [StylePresets.Align, StylePresets.Size, StylePresets.Tone, StylePresets.Spacing], [],
            "Formatted text: the body of a post, a paragraph at a time.")),

        new("block.quote", new FieldDraft("Quote", "Quotation", false,
            [P("text", "text", "Quotation", required: true, help: "The words, without quotation marks.", maxLength: 1000) with { Kind = PropertyKind.Text },
             P("saidBy", "spokenByCharacter", "Said by"),
             P("source", "citation", "Source", help: "Where it was said or written.") with { Multiple = false }],
            [StylePresets.Align, StylePresets.Tone], [],
            "A quotation and who said it.")),

        new("block.image", new FieldDraft("Image", "ImageObject", false,
            [P("image", "contentUrl", "Image", required: true, help: "The image file.") with { Accept = AcceptFor("ImageObject", "contentUrl") },
             P("alt", "description", "Alternative text", required: true,
               help: "What the image shows, for people who cannot see it and for search engines.", maxLength: 250),
             // The image's own description: not a schema.org value, since JSON-LD takes it in place of the alt text.
             new FieldProperty("description", "Description", PropertyKind.Text, HelpText: "What the picture is about: who, where and when. Search engines read it.",
               MaxLength: 1000, Widget: FormModes.Textarea),
             P("caption", "caption", "Caption", maxLength: 300),
             P("credit", "creditText", "Credit"),
             P("keywords") with { HelpText = "Words the image is found by." }],
            [StylePresets.Width, StylePresets.Aspect, StylePresets.Align], [],
            "An image with its alternative text, description, keywords, caption and credit.")),

        new("block.video", new FieldDraft("Video", "VideoObject", false,
            [P("video", "contentUrl", "Video", required: true, help: "The video file.") with { Accept = AcceptFor("VideoObject", "contentUrl") },
             P("title", "name", "Title", required: true, help: "The video's title.", maxLength: 110),
             P("description", "description", "Description", required: true, maxLength: 300),
             P("thumbnail", "thumbnailUrl", "Thumbnail", required: true, help: "Search engines show it; Google requires it."),
             P("uploadDate", required: true),
             P("duration"),
             P("transcript"),
             AdPlan()],
            [StylePresets.Width, StylePresets.Aspect], [],
            "A video with what search engines need to show it.")),

        new("block.audio", new FieldDraft("Audio", "AudioObject", false,
            [P("audio", "contentUrl", "Audio", required: true, help: "The audio file.") with { Accept = AcceptFor("AudioObject", "contentUrl") },
             P("title", "name", "Title", required: true, help: "The recording's title.", maxLength: 110),
             P("description", "description", "Description", maxLength: 300),
             P("duration"),
             P("transcript")],
            [StylePresets.Width], [],
            "An audio recording with its transcript.")),

        new("block.gallery", new FieldDraft("Gallery", "ImageGallery", false,
            [P("title", "name", "Title", help: "Shown above the gallery."),
             P("description", "description", "Description", maxLength: 300)],
            [StylePresets.Columns, StylePresets.Spacing],
            [new ChildRule("block.image", 1, 100)],
            "A gallery of images.")),

        new(Embed, new FieldDraft("Embed", "WebPageElement", false,
            [new FieldProperty("url", "Address", PropertyKind.Embed, Required: true,
                 HelpText: "The address of a tweet, a YouTube video, an Instagram post or a Facebook video."),
             new FieldProperty("caption", "Caption", PropertyKind.Text, HelpText: "Shown under it.", MaxLength: 300)],
            [StylePresets.Width, StylePresets.Align], [],
            "A post or a video of another site (X, YouTube, Instagram, Facebook), shown after the reader agrees to load it.")),

        new(Factbox, new FieldDraft("Factbox", "WPSideBar", false,
            [new FieldProperty("title", "Title", PropertyKind.Text, Required: true, SchemaProperty: "name",
                 HelpText: "The box's heading, e.g. Key facts.", MaxLength: 120),
             new FieldProperty("items", "Facts", PropertyKind.Text, Required: true, Multiple: true,
                 HelpText: "One short fact each, e.g. Founded: 1952.", MaxLength: 300),
             new FieldProperty("source", "Source", PropertyKind.Text, HelpText: "Where the facts come from.", MaxLength: 300)],
            [StylePresets.Tone, StylePresets.Background, StylePresets.Width], [],
            "A titled box of key facts beside the story, with their source.")),

        new(Correction, new FieldDraft("Correction", "CorrectionComment", false,
            [new FieldProperty("kind", "Kind", PropertyKind.Choice, Required: true,
                 HelpText: "correction: something was wrong; update: something new was added; clarification: something was unclear.",
                 Options: [.. CorrectionKinds], Translatable: false),
             new FieldProperty("text", "Note", PropertyKind.Text, Required: true, SchemaProperty: "text",
                 HelpText: "What was wrong and what is right, or what changed.", MaxLength: 1000),
             new FieldProperty("date", "Date", PropertyKind.Date, Required: true, SchemaProperty: "datePublished",
                 HelpText: "When the note was added.")],
            [StylePresets.Spacing], [],
            "An editor's note on the post: a correction, an update or a clarification, with its date.")),

        new(Listing, new FieldDraft("Listing", "WebPageElement", false,
            [new FieldProperty("listing", "Listing", PropertyKind.Lookup, Required: true, Translatable: false,
                 HelpText: "A listing of the Real Estate module. The card shows only while it is on the market.",
                 Lookup: new LookupBinding("realestate.listings", Mode: LookupMode.Picker)),
             new FieldProperty("hidePrice", "Hide the price", PropertyKind.Boolean, Translatable: false,
                 HelpText: "Leave the price out of the card.")],
            [StylePresets.Spacing, StylePresets.Width], [],
            "One property listing of the Real Estate module, as a card in the post.")),

        new(PostList, new FieldDraft("Post list", "WebPageElement", false,
            [new FieldProperty("source", "Which posts", PropertyKind.Choice, Required: true,
                 HelpText: "latest: the newest posts; section or tag: the newest ones filed there; post: one post.",
                 Options: ["latest", "section", "tag", "post"], Translatable: false),
             new FieldProperty("display", "Show each post as", PropertyKind.Choice,
                 HelpText: "The post kind's list display (card when empty).", Options: ["card", "teaser", "list-item"], Translatable: false),
             new FieldProperty("post", "Post", PropertyKind.Text, HelpText: "The post's public id, when Which posts is post.",
                 MaxLength: 64, Translatable: false),
             new FieldProperty("section", "Section", PropertyKind.Term, HelpText: "When Which posts is section."),
             new FieldProperty("tag", "Tag", PropertyKind.Keyword, HelpText: "When Which posts is tag."),
             new FieldProperty("count", "How many", PropertyKind.Integer, HelpText: "1 to 20; 5 when empty.", Minimum: 1, Maximum: 20),
             new FieldProperty("heading", "Heading", PropertyKind.Text, HelpText: "Shown above the posts.", MaxLength: 200)],
            [StylePresets.Spacing, StylePresets.Tone], [],
            "Other posts on a front or a page: one post, or the newest ones of a section, a tag or the whole site.")),

        new("block.section", new FieldDraft("Section", "WebPageElement", false,
            [P("heading", "headline", "Heading", required: true, help: "The section's title; its level comes from the outline.", maxLength: 200),
             new FieldProperty("anchor", "Anchor", PropertyKind.Text, HelpText: "A short name for links to this section (#anchor), e.g. timeline.",
                 MaxLength: 64, Translatable: false)],
            [StylePresets.Spacing, StylePresets.Tone], BlocksAndSections,
            "A titled part of a body, which may hold blocks and sections.")),

        new("block.body", new FieldDraft("Body", "WebPageElement", false,
            [], [StylePresets.Spacing], BlocksAndSections,
            "A post's body: its blocks and sections, in order. Every starter post holds one.")),

        new("post.article", new FieldDraft("Article", "Article", true,
            PostValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("Article"),
            "A general article, its body made of blocks and sections.", Groups: PostGroups, UrlPrefix: "articles")),

        new("post.news", new FieldDraft("News", "NewsArticle", true,
            NewsValues(P("dateline"), P("isAccessibleForFree", "isAccessibleForFree", "Free to read")),
            [StylePresets.Layout, StylePresets.Tone], OneBody("NewsArticle"),
            "A news story, with its dateline.", Groups: PostGroups, UrlPrefix: "news")),

        new("post.review", new FieldDraft("Review", "Review", true,
            PostValues(P("itemReviewed", required: true), P("reviewRating")),
            [StylePresets.Layout, StylePresets.Tone], OneBody("Review"),
            "A review of a film, a book, a product or a place, with its rating.", Groups: PostGroups, UrlPrefix: "reviews")),

        new("post.blog", new FieldDraft("Blog post", "BlogPosting", true,
            PostValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("BlogPosting"),
            "A blog post, its body made of blocks and sections.", Groups: PostGroups, UrlPrefix: "blog")),

        new("post.video", new FieldDraft("Video", "VideoObject", true,
            VideoValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("VideoObject"),
            "A video as a post of its own, with what search engines need to show it.", Groups: PostGroups,
            UrlPrefix: "videos")),

        new("post.reportage", new FieldDraft("Reportage", "ReportageNewsArticle", true,
            PostValues(P("dateline"), P("isAccessibleForFree", "isAccessibleForFree", "Free to read")),
            [StylePresets.Layout, StylePresets.Tone], OneBody("ReportageNewsArticle"),
            "Factual reporting, from the scene or from sources.", Groups: PostGroups, UrlPrefix: "reportage")),

        new("post.photo-story", new FieldDraft("Photo story", "Article", true,
            PostValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("Article"),
            "A story told mainly in pictures, with image galleries in its body.", Groups: PostGroups,
            UrlPrefix: "photo-stories")),

        new(Recipe, new FieldDraft("Recipe", "Recipe", true,
            RecipeValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("Recipe"),
            "A recipe with its ingredients, steps and times, and a body for the story around it.", Groups: PostGroups,
            UrlPrefix: "recipes")),

        new(MatchReport, new FieldDraft("Match report", "NewsArticle", true,
            NewsValues(P("dateline")),
            [StylePresets.Layout, StylePresets.Tone], OneBody("NewsArticle"),
            "A report on one match of a tournament: how it went, its scorers and what it means for the table.", Groups: PostGroups,
            UrlPrefix: "match-reports")),

        new("post.other", new FieldDraft("Other", "Article", true,
            PostValues(), [StylePresets.Layout, StylePresets.Tone], OneBody("Article"),
            "A post of no other kind, its body made of blocks and sections.", Groups: PostGroups, UrlPrefix: "posts")),
    ];

    /// <summary>A starter field by key, or null.</summary>
    public static StarterField? Find(string key) => All.FirstOrDefault(f => f.Key == key);

    /// <summary>The keys with every child they need, in install order (children first).</summary>
    public static IReadOnlyList<string> WithChildren(IEnumerable<string> keys)
    {
        var wanted = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<string>(keys);
        while (queue.TryDequeue(out var key))
        {
            if (!wanted.Add(key) || Find(key) is not { } field) continue;
            foreach (var child in field.Draft.Children) queue.Enqueue(child.FieldKey);
        }
        return [.. All.Select(f => f.Key).Where(wanted.Contains)];
    }
}
