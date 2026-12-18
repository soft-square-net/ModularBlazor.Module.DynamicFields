using soft.square.net.Module.DynamicFields.Dialogs;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Tests;

public sealed class VideoWidgetTests
{
    [Fact]
    public void The_ad_breaks_of_a_saved_plan_are_counted()
    {
        Assert.Equal(2, VideoAdPlanSummary.Breaks("""{"type":"mudtail-ad-plan","breaks":[{},{}]}"""));
        Assert.Equal(0, VideoAdPlanSummary.Breaks("not json"));
        Assert.Equal(0, VideoAdPlanSummary.Breaks(null));
    }

    [Fact]
    public void Only_a_single_asset_offers_the_player()
    {
        Assert.Contains(FormModeView.Player, FormModeView.WidgetsFor(PropertyKind.Asset, false));
        Assert.DoesNotContain(FormModeView.Player, FormModeView.WidgetsFor(PropertyKind.Asset, true));
    }
}
