using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;
using Core = soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// Sample posts made with the real starter fields (DynamicFields' StarterFields, read through the API's JSON), the files,
/// concepts and people they name, and the page they are shown on.
/// </summary>
public static class TestData
{
    /// <summary>A post kind whose body is a <c>block.body</c> (filling <c>articleBody</c>), as posts will be after the D2 migration.</summary>
    public const string Longform = "post.longform";

    /// <summary>A starter field as a published version 1, through the API's JSON (Core's FieldSnapshot → RenderField).</summary>
    public static RenderField Field(string key)
    {
        Core.FieldDraft draft;
        if (key == Longform)
        {
            var article = Core.StarterFields.Find("post.article")!.Draft;
            draft = article with { Title = "Longform", Children = [new Core.ChildRule("block.body", 1, 1, "articleBody")], UrlPrefix = "longform" };
        }
        else draft = Core.StarterFields.Find(key)!.Draft;
        return JsonSerializer.Deserialize<RenderField>(JsonSerializer.Serialize(Snapshot(key, draft), Core.FieldJson.Options), RenderJson.Options)!;
    }

    public static Core.FieldSnapshot Snapshot(string key, Core.FieldDraft draft) =>
        new(key, 1, draft.Title, draft.Description, draft.SchemaType, draft.CanBeRoot, draft.Properties, draft.Style,
            [.. draft.Children.Select(c => new Core.PinnedChild(c.FieldKey, 1, c.Min, c.Max, c.SchemaProperty))], draft.EditorDialog,
            draft.Groups, draft.UrlPrefix);

    /// <summary>Every starter field (and the longform post) at version 1.</summary>
    public static RenderCatalog Catalog()
    {
        var catalog = new RenderCatalog();
        foreach (var starter in Core.StarterFields.All) catalog.Add(Field(starter.Key));
        catalog.Add(Field(Longform));
        return catalog;
    }

    public static JsonElement J(object value) => JsonSerializer.SerializeToElement(value, RenderJson.Options);

    public static RenderContent C(string field, object content, object? style = null, string? id = null, params RenderContent[] children) =>
        new(field, 1, J(content), style is null ? default : J(style), children.Length == 0 ? null : children, id);

    // ---- Files, concepts, people ----

    private static readonly int[] Widths = [320, 640, 960, 1200, 1280, 1920];

    private static readonly (string Name, double Ratio)[] Ratios = [("16:9", 16 / 9.0), ("4:3", 4 / 3.0), ("1:1", 1), ("1.91:1", 40 / 21.0), ("3:4", 0.75)];

    /// <summary>An image as Storage's info describes it: its crops at the standard widths, none wider than the file.</summary>
    public static RenderImage Image(string id, int width, int height, string slug, string? alt = null, string? credit = null, string? license = null)
    {
        var crops = new List<ImageCrop>
        {
            new("original", Math.Round(width / (double)height, 4),
                [.. Widths.Where(w => w <= width).Select(w => new ImageSize(w, (int)Math.Round(w * height / (double)width)))])
        };
        foreach (var (name, ratio) in Ratios)
        {
            var maxWidth = Math.Min(width, (int)(height * ratio));
            crops.Add(new(name, Math.Round(ratio, 4), [.. Widths.Where(w => w <= maxWidth).Select(w => new ImageSize(w, (int)Math.Round(w / ratio)))]));
        }
        return new RenderImage(id, width, height, $"/api/storage/public/acme/{id}", slug, "v1abc", ["webp", "jpg"], crops,
            Alt: alt, CreditText: credit, License: license, AcquireLicensePage: license is null ? null : "https://example.test/licensing");
    }

    public static RenderSources Sources(string culture) => new()
    {
        AssetOrigin = "https://api.example.test",
        Images = new Dictionary<string, RenderImage>
        {
            ["img-metro"] = Image("img-metro", 2400, 1600, "cairo-metro-line-4", credit: "Photo: A. Hassan / Agency", license: "https://example.test/license"),
            ["img-station"] = Image("img-station", 1600, 1067, "station"),
            ["img-map"] = Image("img-map", 1200, 1200, "map"),
            ["img-og"] = Image("img-og", 1920, 1080, "metro-social", alt: culture == "ar" ? "قطار المترو" : "The metro train"),
            ["img-small"] = Image("img-small", 640, 480, "small")
        },
        Files = new Dictionary<string, RenderFile>
        {
            ["vid-tour"] = new("https://cdn.example.test/tour.mp4", "tour.mp4", "video/mp4", 1920, 1080)
        },
        Concepts = new Dictionary<string, RenderConcept>
        {
            ["kw-metro"] = new(culture == "ar" ? "مترو القاهرة" : "Cairo Metro", "Organization", culture == "ar" ? "شبكة المترو" : "The metro network",
                ["https://www.wikidata.org/wiki/Q11887"], "https://news.example.test/" + culture + "/tags/cairo-metro"),
            ["kw-transport"] = new(culture == "ar" ? "النقل" : "Transport", null, null, null, "https://news.example.test/" + culture + "/tags/transport"),
            ["term-cities"] = new(culture == "ar" ? "مدن" : "Cities", Url: "https://news.example.test/" + culture + "/cities")
        },
        Authors = new Dictionary<string, RenderPerson>
        {
            ["Sara Adel"] = new("Sara Adel", "https://news.example.test/en/authors/sara-adel", "Transport correspondent"),
            ["سارة عادل"] = new("سارة عادل", "https://news.example.test/ar/authors/sara-adel")
        }
    };

    public static PageInfo Page(string slug, string culture, bool amp = true, IReadOnlyList<string>? languages = null) => new()
    {
        Url = $"https://news.example.test/{culture}/news/{slug}",
        AmpUrl = $"https://news.example.test/{culture}/news/{slug}/amp",
        AmpEnabled = amp,
        Translations = (languages ?? ["en", "ar"]).ToDictionary(l => l, l => $"https://news.example.test/{l}/news/{slug}"),
        OriginalLanguage = "en",
        SiteName = culture == "ar" ? "أخبار المثال" : "Example News",
        TitleTemplates = new Dictionary<string, string> { ["en"] = "{title} | {site}", ["ar"] = "{title} - {site}" },
        XSite = "examplenews",
        Publisher = new RenderPublisher("Example News", "https://news.example.test", "https://news.example.test/logo.png", 600, 60),
        Now = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero)
    };

    // ---- Posts ----

    /// <summary>A news story: blocks straight under the post (today's posts), with a gallery and a quote.</summary>
    public static RenderContent News(string culture)
    {
        var ar = culture == "ar";
        return C("post.news", new
        {
            headline = ar ? "افتتاح الخط الرابع لمترو القاهرة" : "Cairo opens metro Line 4",
            description = ar ? "يربط الخط الجديد الجيزة بالقاهرة الجديدة ويخدم مليون راكب يوميا." : "The new line links Giza to New Cairo and will carry a million riders a day.",
            image = "img-metro",
            imageAlt = ar ? "قطار على رصيف محطة الخط الرابع" : "A train at a Line 4 platform",
            author = new[] { ar ? "سارة عادل" : "Sara Adel" },
            datePublished = "2026-11-30T08:00:00+02:00",
            dateModified = "2026-11-30T10:30:00+02:00",
            section = "term-cities",
            keywords = new[] { "kw-metro", "kw-transport" },
            about = new[] { "kw-metro" },
            dateline = ar ? "القاهرة" : "CAIRO",
            isAccessibleForFree = true,
            ogTitle = ar ? "الخط الرابع يفتتح اليوم" : "Line 4 opens today",
            ogImage = "img-og",
            xDescription = ar ? "مليون راكب يوميا" : "A million riders a day"
        }, id: "post-1", children:
        [
            C("block.paragraph", new { text = ar ? "<p>افتتح <strong>الخط الرابع</strong> اليوم.</p>" : "<p>Line 4 opened <strong>today</strong>.</p><script>alert(1)</script>" }, id: "p1"),
            C("block.heading", new { text = ar ? "المحطات" : "The stations" }, new { level = "h4" }, id: "h1"),
            C("block.image", new { image = "img-station", alt = ar ? "محطة جديدة" : "A new station", caption = ar ? "محطة الجيزة" : "Giza station", credit = "Photo: M. Ali" }, id: "i1"),
            C("block.quote", new { text = ar ? "إنه يوم عظيم" : "It is a great day", saidBy = ar ? "الوزير" : "The minister" }, id: "q1"),
            C("block.gallery", new { title = ar ? "صور" : "Pictures" }, id: "g1", children:
            [
                C("block.image", new { image = "img-map", alt = ar ? "خريطة" : "The route map" }, id: "g1-1"),
                C("block.image", new { image = "img-small", alt = ar ? "عربة" : "A carriage" }, id: "g1-2")
            ])
        ]);
    }

    /// <summary>A longform article whose body holds sections in sections: the outline's heading levels.</summary>
    public static RenderContent LongformPost(string culture)
    {
        var ar = culture == "ar";
        return C(Longform, new
        {
            headline = ar ? "كيف بني الخط الرابع" : "How Line 4 was built",
            description = ar ? "قصة عشر سنوات من الحفر تحت القاهرة." : "Ten years of digging under Cairo, told by the people who did it.",
            image = "img-metro",
            imageAlt = ar ? "آلة حفر الأنفاق" : "The tunnel boring machine",
            author = new[] { ar ? "سارة عادل" : "Sara Adel" },
            datePublished = "2026-11-20T09:00:00+02:00",
            keywords = new[] { "kw-metro" },
            seoTitle = ar ? "بناء الخط الرابع" : "Building Line 4: the full story"
        }, id: "post-2", children:
        [
            C("block.body", new { }, id: "body", children:
            [
                C("block.paragraph", new { text = ar ? "<p>بدأ كل شيء في ٢٠١٦.</p>" : "<p>It all began in 2016.</p>" }, id: "b1"),
                C("block.section", new { heading = ar ? "الحفر" : "The digging", anchor = "digging" }, id: "s1", children:
                [
                    C("block.paragraph", new { text = ar ? "<h1>عنوان داخلي</h1><p>آلات ضخمة.</p>" : "<h1>An inner title</h1><p>Huge machines.</p>" }, id: "s1-p"),
                    C("block.section", new { heading = ar ? "النفق" : "The tunnel" }, id: "s1-s", children:
                    [
                        C("block.heading", new { text = ar ? "الأرقام" : "The numbers" }, id: "s1-s-h"),
                        C("block.image", new { image = "img-station", alt = ar ? "نفق" : "The tunnel" }, id: "s1-s-i")
                    ])
                ]),
                C("block.section", new { heading = ar ? "الافتتاح" : "Opening day" }, id: "s2", children:
                [
                    C("block.text", new { text = ar ? "النهاية." : "The end." }, id: "s2-t")
                ])
            ])
        ]);
    }

    /// <summary>A video post with its own canonical (copied from a partner) and noindex.</summary>
    public static RenderContent VideoPost(string culture) => C("post.video", new
    {
        headline = culture == "ar" ? "جولة في الخط الرابع" : "A ride on Line 4",
        description = culture == "ar" ? "جولة مصورة من محطة إلى محطة." : "A filmed ride from end to end, station by station.",
        image = "img-og",
        author = new[] { "Sara Adel" },
        datePublished = "2026-11-30T12:00:00+02:00",
        video = "vid-tour",
        embedUrl = "https://player.example.test/tour",
        duration = "PT4M30S",
        noindex = true,
        canonical = "https://partner.example.test/videos/line-4-ride",
        xTitle = "Ride Line 4 with us",
        xImage = "img-station"
    }, id: "post-3");
}
