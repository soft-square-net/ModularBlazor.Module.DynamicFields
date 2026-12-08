using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.ContentValidation;

/// <summary>
/// The issue codes: unique and stable, each with its Arabic text (the same placeholders as the English), and the list in
/// docs/issue-codes.md kept in step. Run with DF_UPDATE_DOCS=1 to rewrite the doc's table after adding a code.
/// </summary>
public sealed partial class IssueCodesTests
{
    [Fact]
    public void CodesAreUniqueKebabCase()
    {
        IssueCodes.All.Count.ShouldBeGreaterThan(50);
        IssueCodes.All.Select(c => c.Code).ShouldBeUnique();
        IssueCodes.All.Select(c => c.Text).ShouldBeUnique();
        foreach (var code in IssueCodes.All) Kebab().IsMatch(code.Code).ShouldBeTrue(code.Code);
    }

    [Fact]
    public void EveryCodeHasItsArabicText()
    {
        var arabic = Arabic();
        foreach (var code in IssueCodes.All)
        {
            arabic.TryGetValue(code.Text, out var text).ShouldBeTrue($"{code.Code}: no Arabic for \"{code.Text}\" in i18n/ar.json");
            string.IsNullOrWhiteSpace(text).ShouldBeFalse(code.Code);
            text.ShouldNotBe(code.Text, code.Code);
            Placeholders(text!).ShouldBe(Placeholders(code.Text), ignoreOrder: true, $"{code.Code}: the Arabic text has other placeholders");
        }
    }

    [Fact]
    public void TheMessageFollowsTheUiCulture()
    {
        var english = In("en", () => IssueCodes.MaxLength.At("/content/title", ("label", "Title"), ("max", 120)));
        var arabic = In("ar", () => IssueCodes.MaxLength.At("/content/title", ("label", "العنوان"), ("max", 120)));

        english.ShouldBe(new ContentIssue("/content/title", "Title has at most 120 characters.", "max-length", english.Args));
        english.Args.ShouldBe(new Dictionary<string, string> { ["label"] = "Title", ["max"] = "120" });
        arabic.Code.ShouldBe("max-length");
        arabic.Message.ShouldBe("«العنوان» من 120 حرفاً على الأكثر.");
        // Another language than Arabic reads English; numbers and lists in args do not depend on the culture.
        var french = In("fr", () => IssueCodes.NotOption.At("/content/kind", ("label", "Kind"), ("options", new[] { "a", "b" }), ("x", 1.5m)));
        french.Message.ShouldBe("Kind is one of: a, b.");
        french.Args!["x"].ShouldBe("1.5");
    }

    [Fact]
    public void TheValidatorsReportCodes()
    {
        var issues = In("ar", () => ContentTreeValidator.ValidateValues(Samples.Publish("block.image", Samples.Image(), new Dictionary<string, int>()), Samples.Json("""{"caption": 5, "x": 1}"""), Samples.Json("""{"width": "huge"}""")));
        issues.ShouldNotBeEmpty();
        foreach (var issue in issues)
        {
            IssueCodes.Find(issue.Code).ShouldNotBeNull(issue.Message);
            issue.Message.ShouldBe(In("ar", () => IssueCodes.Message(IssueCodes.Find(issue.Code)!, issue.Args)));
        }
    }

    [Fact]
    public void TheDocListsEveryCode()
    {
        var path = Path.Combine(RepositoryRoot(), "docs", "issue-codes.md");
        var doc = File.ReadAllText(path).ReplaceLineEndings("\n");
        var start = doc.IndexOf(Begin, StringComparison.Ordinal);
        var end = doc.IndexOf(End, StringComparison.Ordinal);
        (start >= 0 && end > start).ShouldBeTrue($"{path} needs the markers {Begin} and {End}");
        var current = doc[(start + Begin.Length)..end];
        var expected = Table();
        if (current != expected && Environment.GetEnvironmentVariable("DF_UPDATE_DOCS") == "1")
        {
            File.WriteAllText(path, doc[..(start + Begin.Length)] + expected + doc[end..]);
            return;
        }
        current.ShouldBe(expected, "docs/issue-codes.md is behind IssueCodes: run the unit tests with DF_UPDATE_DOCS=1");
    }

    private const string Begin = "<!-- codes -->\n";
    private const string End = "<!-- /codes -->";

    private static string Table()
    {
        var arabic = Arabic();
        var table = new StringBuilder("| Code | English | العربية |\n| --- | --- | --- |\n");
        foreach (var code in IssueCodes.All)
            table.Append($"| `{code.Code}` | {Cell(code.Text)} | {Cell(arabic.GetValueOrDefault(code.Text, ""))} |\n");
        return table.ToString();
    }

    private static string Cell(string text) => text.Replace("|", "\\|");

    private static Dictionary<string, string> Arabic()
    {
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream("i18n/ar.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(m => m.Value).Distinct();

    private static T In<T>(string culture, Func<T> run)
    {
        var (ui, current) = (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture);
        CultureInfo.CurrentUICulture = CultureInfo.CurrentCulture = new CultureInfo(culture);
        try { return run(); }
        finally { (CultureInfo.CurrentUICulture, CultureInfo.CurrentCulture) = (ui, current); }
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (dir.EnumerateFiles("*.slnx").Any()) return dir.FullName;
        throw new InvalidOperationException("The repository root (the .slnx) was not found.");
    }

    [GeneratedRegex("^[a-z]+(-[a-z]+)*$")]
    private static partial Regex Kebab();

    [GeneratedRegex(@"\{[a-zA-Z]+\}")]
    private static partial Regex Placeholder();
}
