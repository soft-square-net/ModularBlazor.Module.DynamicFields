using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>A value's width in the editor: 1 to 12 columns of a row, or none for the whole row.</summary>
public class ValueWidthTests
{
    private static FieldProperty Checked(int? width) => FieldRules.Check("block.media",
        new("Media block", "MediaObject", false, [new FieldProperty("caption", "Caption", PropertyKind.Text, Width: width)], [], [])).Properties.Single();

    [Theory]
    [InlineData(null, null)]
    [InlineData(1, 1)]
    [InlineData(6, 6)]
    [InlineData(12, null)]
    public void TheWholeRowIsStoredAsNoWidth(int? width, int? stored) => Checked(width).Width.ShouldBe(stored);

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-6)]
    public void AWidthOutsideTheRowIsRefused(int width) => Should.Throw<Exception>(() => Checked(width)).Message.ShouldContain("caption");
}
