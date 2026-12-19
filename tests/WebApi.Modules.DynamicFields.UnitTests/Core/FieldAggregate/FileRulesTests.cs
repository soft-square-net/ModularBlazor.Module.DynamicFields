using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A file value's rules: what one file breaks, and the checks of the rules themselves.</summary>
public class FileRulesTests
{
    private static readonly ValueRules Limits = new(Extensions: [".jpg", ".png"], MinSize: 10 * 1024, MaxSize: 2 * 1024 * 1024, MinWidth: 1200, MinHeight: 600);

    private static LogicValue Asset(ValueRules? rules, string kind = "Asset") => new("cover", "Cover", kind, false, false, rules, null);

    private static List<string> Broken(FileFacts file)
    {
        var found = new List<RuleFinding>();
        RuleChecks.CheckFile(Asset(Limits), Limits, null, file, found);
        return [.. found.Select(f => $"{f.Code} {string.Join(",", f.Args.Where(a => a.Key != "label").Select(a => a.Value))}")];
    }

    [Theory]
    [InlineData("Photo.JPG")]
    [InlineData("a.b.png")]
    public void AFileWithinEveryLimitBreaksNone(string name) => Broken(new(name, 500_000, 1200, 600)).ShouldBeEmpty();

    [Fact]
    public void EachLimitIsReported()
    {
        Broken(new("clip.gif", 100, 800, 400)).ShouldBe(
            ["file-type .jpg, .png", "file-too-small 10 KB", "image-too-narrow 1200", "image-too-short 600"]);
        Broken(new("x.png", 3 * 1024 * 1024)).ShouldBe(["file-too-large 2 MB"]);
    }

    [Fact]
    public void WhatIsNotKnownBreaksNothing()
    {
        Broken(new()).ShouldBeEmpty();
        // An SVG Storage gives no size in pixels for.
        Broken(new("logo.png", 20_000, 0, 0)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(500, "500 B")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(5 * 1024 * 1024, "5 MB")]
    public void ASizeReadsInItsUnit(long bytes, string text) => RuleChecks.SizeText(bytes).ShouldBe(text);

    [Fact]
    public void ExtensionsAreKeptInOneShape() =>
        RuleValidation.Normalize(new(Extensions: ["JPG", " *.png ", ".jpg", ""]))!.Extensions.ShouldBe([".jpg", ".png"]);

    [Fact]
    public void RulesThatCanWorkHaveNoProblem() => RuleValidation.Check([Asset(Limits)]).ShouldBeEmpty();

    [Fact]
    public void RulesThatCannotWorkAreRefused()
    {
        RuleValidation.Check([Asset(new(MinWidth: 10), "Text")]).Count.ShouldBe(1);
        RuleValidation.Check([Asset(new(Extensions: [".j p g"]))]).Count.ShouldBe(1);
        RuleValidation.Check([Asset(new(MinSize: 10, MaxSize: 5))]).Count.ShouldBe(1);
        RuleValidation.Check([Asset(new(MinSize: 0))]).Count.ShouldBe(1);
        RuleValidation.Check([Asset(new(MinHeight: 0))]).Count.ShouldBe(1);
    }
}
