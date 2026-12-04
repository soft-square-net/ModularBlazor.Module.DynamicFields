using System.Net;
using soft.square.net.Module.DynamicFields.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>
/// The Displays tab offers the AMP tree only while the tenant uses AMP (Module.Seo's site settings, read as ContentDesigner's
/// studio reads them); without Module.Seo, or when it can't be reached, the AMP tree stays offered. The AMP tree itself is
/// never changed by the setting.
/// </summary>
public class AmpTreesTests
{
    private sealed class Seo(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add(request);
            return Task.FromResult(answer(request));
        }
    }

    private static HttpResponseMessage Json(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json")
    };

    private static HttpResponseMessage Settings(bool amp) =>
        Json($$"""{ "version": 3, "indexable": true, "amp": {{(amp ? "true" : "false")}}, "hosts": {}, "languages": ["en"], "thinTagThreshold": 3, "llmsTxt": false }""");

    private static (HttpTenantAmp Amp, Seo Seo) Reader(Func<HttpRequestMessage, HttpResponseMessage> answer, string? tenant = null)
    {
        var seo = new Seo(answer);
        return (new HttpTenantAmp(new HttpClient(seo) { BaseAddress = new Uri("http://localhost/") }, tenant), seo);
    }

    private static readonly IReadOnlyList<DisplayIssue> Issues =
    [
        new() { Path = "/trees/default/property", Message = "default" },
        new() { Path = "/trees/amp/children/0/property", Message = "amp" },
        new() { Path = "/trees/amp", Message = "amp role", Warning = true },
        new() { Path = "/title", Message = "title" }
    ];

    [Fact]
    public async Task With_amp_on_the_amp_tree_is_offered()
    {
        var (amp, seo) = Reader(_ => Settings(amp: true), "acme");

        var offered = await AmpTrees.OfferedAsync(amp, TestContext.Current.CancellationToken);

        offered.ShouldBeTrue();
        var call = seo.Calls.ShouldHaveSingleItem();
        call.RequestUri!.AbsolutePath.ShouldBe("/api/seo/site/settings.json");
        call.Headers.GetValues("X-Tenant").ShouldBe(["acme"]);
        AmpTrees.Devices(offered).ShouldBe(DisplayEditor.Devices);
        AmpTrees.Shown(Issues, offered).ShouldBe(Issues);
        AmpTrees.Request(offered).ShouldBeNull(); // the API checks every tree, as before
    }

    [Fact]
    public async Task With_amp_off_the_amp_tree_is_not_offered_and_blocks_nothing()
    {
        var (amp, _) = Reader(_ => Settings(amp: false));

        var offered = await AmpTrees.OfferedAsync(amp, TestContext.Current.CancellationToken);

        offered.ShouldBeFalse();
        AmpTrees.Devices(offered).ShouldBe([RM.Device.Default, RM.Device.Mobile, RM.Device.Tablet, RM.Device.Desktop]);
        AmpTrees.Shown(Issues, offered).Select(i => i.Message).ShouldBe(["default", "title"]);
        AmpTrees.Request(offered).ShouldBe(false); // ?amp=false: the AMP tree's problems are warnings
    }

    [Fact]
    public async Task With_amp_off_the_amp_tree_is_still_saved_as_it_is()
    {
        var (amp, _) = Reader(_ => Settings(amp: false));
        (await AmpTrees.OfferedAsync(amp, TestContext.Current.CancellationToken)).ShouldBeFalse();
        var editor = new DisplayEditor("card", new Dictionary<string, string> { ["en"] = "Card" }, null, new DisplayTrees
        {
            Default = new DisplayNode { Kind = "value", Id = "image", Property = "asset", As = "image" },
            Amp = new DisplayNode { Kind = "value", Id = "amp-image", Property = "asset", As = "image" }
        });
        var before = editor.Signature();

        var draft = editor.ToDraft();

        draft.Trees.Amp.ShouldNotBeNull().Id.ShouldBe("amp-image");
        editor.HasTree(RM.Device.Amp).ShouldBeTrue();
        editor.Signature().ShouldBe(before); // not dirty
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]           // Module.Seo is not installed: the gateway has no route
    [InlineData(HttpStatusCode.ServiceUnavailable)] // installed but down
    [InlineData(HttpStatusCode.Forbidden)]          // not on for the tenant
    public async Task Without_an_answer_from_module_seo_the_amp_tree_stays(HttpStatusCode status)
    {
        var (amp, _) = Reader(_ => new HttpResponseMessage(status));

        (await amp.AmpAsync(TestContext.Current.CancellationToken)).ShouldBeNull();
        (await AmpTrees.OfferedAsync(amp, TestContext.Current.CancellationToken)).ShouldBeTrue();
    }

    [Fact]
    public async Task An_unreachable_or_odd_module_seo_keeps_the_amp_tree()
    {
        var ct = TestContext.Current.CancellationToken;
        (await AmpTrees.OfferedAsync(Reader(_ => throw new HttpRequestException("No route to host.")).Amp, ct)).ShouldBeTrue();
        (await AmpTrees.OfferedAsync(Reader(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>sign in</html>") }).Amp, ct)).ShouldBeTrue();
        (await AmpTrees.OfferedAsync(Reader(_ => Json("""{ "version": 1 }""")).Amp, ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Without_an_http_client_the_amp_tree_stays() =>
        (await AmpTrees.OfferedAsync(null, TestContext.Current.CancellationToken)).ShouldBeTrue();
}
