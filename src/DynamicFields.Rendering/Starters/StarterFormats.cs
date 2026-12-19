namespace soft.square.net.DynamicFields.Rendering.Starters;

/// <summary>A format: a page display of a post kind, its title and a line on what it is for, per language.</summary>
public sealed record PostFormat(string Key, IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Description);

/// <summary>
/// The Personalized Formatter's formats. A <b>format</b> is a page display of a post kind's root field: <c>full</c> is
/// the Standard format and every other one is keyed <c>full-…</c>. All show the same values and the same SEO roles, in
/// the post's reading order, so a reader may get any of them while search engines index the canonical page. The starter
/// library ships the formats below (their trees are in <see cref="StarterDisplays"/>); a tenant copies and changes them,
/// or adds its own <c>full-…</c> displays.
/// </summary>
public static class StarterFormats
{
    public const string Standard = "full";
    public const string Prefix = "full-";
    public const string Visual = "full-visual";
    public const string Skim = "full-skim";
    public const string LongRead = "full-long-read";
    public const string Listen = "full-listen";

    /// <summary>The <c>block.body</c> displays the Visual and Listen formats show the body through.</summary>
    public const string VisualBody = "visual";
    public const string ListenBody = "listen";

    public static IReadOnlyList<PostFormat> All { get; } =
    [
        new(Standard, T("Standard", "قياسي"),
            T("The post as designed: the head, the lead image, then the body.", "المنشور كما صُمّم: الرأس، ثم الصورة الرئيسية، ثم المتن.")),
        new(Visual, T("Visual", "مرئي"),
            T("Images and video first, edge to edge: for photo stories and visual posts.", "الصور والفيديو أولًا وبعرض كامل: للقصص المصوّرة والمنشورات المرئية.")),
        new(Skim, T("Skim", "تصفّح سريع"),
            T("The summary and keywords up front, a smaller image: for quick reading on the go.", "الملخّص والكلمات المفتاحية في البداية وصورة أصغر: للقراءة السريعة أثناء التنقّل.")),
        new(LongRead, T("Long read", "قراءة مطوّلة"),
            T("One reading column with more air: for long articles and reportage.", "عمود قراءة واحد بمسافات أرحب: للمقالات الطويلة والتحقيقات.")),
        new(Listen, T("Listen", "استماع"),
            T("The audio first: for posts with a recording or a podcast.", "الصوت أولًا: للمنشورات التي فيها تسجيل أو بودكاست."))
    ];

    /// <summary>Whether a display key is a format's: <c>full</c> or <c>full-…</c>.</summary>
    public static bool IsFormat(string? key) =>
        key == Standard || (key is { Length: > 5 } && key.StartsWith(Prefix, StringComparison.Ordinal));

    /// <summary>A starter format by its key, or null.</summary>
    public static PostFormat? Find(string key) => All.FirstOrDefault(f => f.Key == key);

    private static IReadOnlyDictionary<string, string> T(string en, string ar) => new Dictionary<string, string> { ["en"] = en, ["ar"] = ar };
}
