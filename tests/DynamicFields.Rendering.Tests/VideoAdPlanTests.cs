using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;
using soft.square.net.DynamicFields.Rendering.Starters;

namespace soft.square.net.DynamicFields.Rendering.Tests;

public sealed class VideoAdPlanTests
{
    [Fact]
    public void A_saved_plan_becomes_options_that_cannot_end_the_script()
    {
        var value = JsonSerializer.SerializeToElement("""{"type":"mudtail-ad-plan","version":1,"breaks":[{"id":"</script><b>"}]}""");

        var options = VideoAdPlan.Read(value);

        Assert.NotNull(options);
        Assert.StartsWith("{\"adPlan\":{", options);
        Assert.DoesNotContain("<", options);
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("""{"type":"other"}""")]
    [InlineData("[1]")]
    public void Anything_else_is_left_out(string text) => Assert.Null(VideoAdPlan.Read(JsonSerializer.SerializeToElement(text)));
}

public sealed class VideoPlayerOutputTests
{
    [Fact]
    public void A_web_page_shows_the_player_around_a_plain_video_and_AMP_does_not()
    {
        var web = GoldenTests.RenderPage("video", "en", Device.Desktop, ampOn: false).Html;
        Assert.Contains("data-mud=\"video\"", web);
        Assert.Contains("data-mud-fallback", web);

        var amp = GoldenTests.RenderPage("video", "en", Device.Amp, ampOn: true).Html;
        Assert.Contains("<amp-video", amp);
        Assert.DoesNotContain("data-mud=\"video\"", amp);
    }
}
