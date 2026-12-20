using soft.square.net.DynamicFields.Rendering;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>Every ratio content can be shown at has a Storage crop.</summary>
public class CropNameTests
{
    [Theory]
    [InlineData("16-9", "16:9")]
    [InlineData("4-3", "4:3")]
    [InlineData("3-2", "3:2")]
    [InlineData("21-9", "21:9")]
    [InlineData("1-1", "1:1")]
    [InlineData("3-4", "3:4")]
    [InlineData("9-16", "9:16")]
    [InlineData("auto", null)]
    public void AnAspectTokenNamesItsCrop(string aspect, string? crop) => Renditions.CropFor(aspect).ShouldBe(crop);
}
