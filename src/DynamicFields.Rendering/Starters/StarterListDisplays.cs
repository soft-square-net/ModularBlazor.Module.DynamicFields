namespace soft.square.net.DynamicFields.Rendering.Starters;

/// <summary>A list display of a post kind: its key, and its title and a line on where it is used, per language.</summary>
public sealed record ListDisplay(string Key, IReadOnlyDictionary<string, string> Title, IReadOnlyDictionary<string, string> Description);

/// <summary>
/// The list displays every starter post kind has (their trees are in <see cref="StarterDisplays"/>): how a post looks in
/// a list (the site's home, section and tag pages, Content's lists, related posts). Each shows the title as a heading at
/// the level the list gives (never an <c>h1</c>), the lead image in a ratio crop with <c>srcset</c>, the summary and the
/// date, and links to the post's page. Render many posts with one of them through
/// <see cref="DisplayPageRenderer.RenderListAsync"/>.
/// </summary>
public static class StarterListDisplays
{
    public const string Card = "card";
    public const string Teaser = "teaser";
    public const string ListItem = "list-item";

    public static IReadOnlyList<ListDisplay> All { get; } =
    [
        new(Card, T("Card", "بطاقة"),
            T("The image on top, then the section, the title, two lines of the summary and the date: for grids.",
              "الصورة في الأعلى، ثم القسم والعنوان وسطران من الملخّص والتاريخ: للشبكات.")),
        new(Teaser, T("Teaser", "تشويقة"),
            T("A square image beside the title, three lines of the summary and the date: for a column of stories.",
              "صورة مربّعة بجانب العنوان وثلاثة أسطر من الملخّص والتاريخ: لعمود من القصص.")),
        new(ListItem, T("List item", "عنصر قائمة"),
            T("A small square image, the title, one line of the summary and the date: for long lists and sidebars.",
              "صورة مربّعة صغيرة والعنوان وسطر من الملخّص والتاريخ: للقوائم الطويلة والأشرطة الجانبية."))
    ];

    /// <summary>Whether a display key is one of the starter list displays.</summary>
    public static bool IsList(string? key) => key is Card or Teaser or ListItem;

    /// <summary>A starter list display by its key, or null.</summary>
    public static ListDisplay? Find(string key) => All.FirstOrDefault(d => d.Key == key);

    private static IReadOnlyDictionary<string, string> T(string en, string ar) => new Dictionary<string, string> { ["en"] = en, ["ar"] = ar };
}
