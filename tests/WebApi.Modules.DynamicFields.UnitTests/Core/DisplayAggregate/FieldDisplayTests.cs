using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate.DisplaySamples;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate;

public class FieldDisplayTests
{
    private static DisplayCheck Check(DisplayDraft draft, bool publishing = false) =>
        DisplayRules.Check("block.image", "card", draft, [ImageV1], publishing);

    [Fact]
    public void PublishingFreezesTheDraftAsTheNextRevision()
    {
        var display = FieldDisplay.Create(Check(ImageCard()), "designer-1", Now);
        display.HasDraftChanges.ShouldBeTrue();

        var first = display.Publish(Check(display.Draft, publishing: true), "designer-1", Now);
        first.Number.ShouldBe(1);
        first.Fits.ShouldBe("^1");
        first.Snapshot.Trees.ShouldBe(display.Draft.Trees);
        display.HasDraftChanges.ShouldBeFalse();
        Should.Throw<DomainException>(() => display.Publish(Check(display.Draft, publishing: true), "designer-1", Now));

        display.SaveDraft(Check(ImageCard() with { Title = new Dictionary<string, string> { ["en"] = "Card 2" } }), Now);
        display.Publish(Check(display.Draft, publishing: true), "designer-1", Now).Number.ShouldBe(2);
        display.LatestRevision.ShouldBe(2);
        display.GetRevision(1)!.Snapshot.Title["en"].ShouldBe("Card");
        display.Published!.Snapshot.Title["en"].ShouldBe("Card 2");
    }

    [Fact]
    public void ItTakesOnlyACheckedDraftOfItself()
    {
        var display = FieldDisplay.Create(Check(ImageCard()), "designer-1", Now);

        Should.Throw<DomainException>(() => display.Publish(Check(display.Draft), "designer-1", Now)).Message.ShouldContain("publishing check");
        Should.Throw<DomainException>(() => display.SaveDraft(DisplayRules.Check("block.image", "teaser", ImageCard(), [ImageV1]), Now));
        Should.Throw<DomainException>(() => display.SaveDraft(Check(ImageCard("^9")), Now));
    }

    [Fact]
    public void TheDraftRoundTripsThroughItsJson()
    {
        var display = FieldDisplay.Create(Check(ImageCard()), "designer-1", Now);
        var json = display.DraftJson;

        var read = System.Text.Json.JsonSerializer.Deserialize<DisplayDraft>(json, DisplayJson.Options)!;
        read.Trees.Default.Nodes![1].If!.HasValue.ShouldBe("caption");
        read.Trees.Default.Tokens!["spacing"].GetString().ShouldBe("sm");
        json.ShouldContain("\"has-value\":\"caption\"");
        json.ShouldContain("\"children\":[");
    }
}
