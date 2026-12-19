using soft.square.net.Module.DynamicFields.Dialogs;

namespace soft.square.net.Module.DynamicFields.Tests;

public sealed class AssetAspectTests
{
    [Theory]
    [InlineData("16-9", "16 / 9")]
    [InlineData("1-1", "1 / 1")]
    [InlineData("9-16", "9 / 16")]
    [InlineData("auto", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    [InlineData("16-0", null)]
    public void An_aspect_token_is_a_css_ratio(string? token, string? css) => AssetAspect.Css(token).ShouldBe(css);
}
