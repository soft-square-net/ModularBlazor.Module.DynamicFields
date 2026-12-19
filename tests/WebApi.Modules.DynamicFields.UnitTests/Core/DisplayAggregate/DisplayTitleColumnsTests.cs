using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate;

/// <summary>A display keeps its newest revision's Arabic and English titles in columns, for <c>dynamicfields.displays</c>.</summary>
public sealed class DisplayTitleColumnsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static FieldDisplay Draft(IReadOnlyDictionary<string, string> title) =>
        FieldDisplay.Create(DisplayRules.Check("block.image", "card", ImageCard() with { Title = title }, [ImageV1]), "u1", Now);

    private static void Publish(FieldDisplay display) =>
        display.Publish(DisplayRules.Check("block.image", "card", display.Draft, [ImageV1], publishing: true), "u1", Now);

    [Fact]
    public void ANeverPublishedDraftListsItsOwnTitles()
    {
        // The template library lists its author's drafts, so the listed titles are the draft's until the first revision.
        var display = Draft(new Dictionary<string, string> { ["en"] = "Card", ["ar"] = "بطاقة" });

        display.PublishedTitleAr.ShouldBe("بطاقة");
        display.PublishedTitleEn.ShouldBe("Card");
    }

    [Fact]
    public void PublishingKeepsTheArabicAndEnglishTitles()
    {
        var display = Draft(new Dictionary<string, string> { ["en"] = "Card", ["ar"] = "بطاقة" });
        Publish(display);

        display.PublishedTitleAr.ShouldBe("بطاقة");
        display.PublishedTitleEn.ShouldBe("Card");
    }

    [Fact]
    public void ARegionalTitleStandsInAndAMissingLanguageIsNull()
    {
        var display = Draft(new Dictionary<string, string> { ["ar-EG"] = "كارت", ["fr"] = "Carte" });
        Publish(display);

        display.PublishedTitleAr.ShouldBe("كارت");
        display.PublishedTitleEn.ShouldBeNull();
    }

    [Fact]
    public void ANewDraftKeepsThePublishedTitlesUntilItIsPublished()
    {
        var display = Draft(new Dictionary<string, string> { ["en"] = "Card" });
        Publish(display);
        display.SaveDraft(DisplayRules.Check("block.image", "card", display.Draft with { Title = new Dictionary<string, string> { ["en"] = "Tile" } }, [ImageV1]), Now);

        display.PublishedTitleEn.ShouldBe("Card");
        Publish(display);
        display.PublishedTitleEn.ShouldBe("Tile");
    }
}
