using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.UseCases.Displays;

/// <summary>
/// The tenant's AMP setting as the display checks read it: Module.Seo's site settings through the gateway, kept a minute
/// per tenant. Without Module.Seo, or before it ever answered, AMP counts as on (every tree is checked, as before).
/// </summary>
public class TenantAmpTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Gateway(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler, IHttpClientFactory
    {
        public List<HttpRequestMessage> Calls { get; } = [];

        public HttpClient CreateClient(string name) => new(this, disposeHandler: false);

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
        Json($$"""{ "version": 3, "indexable": true, "amp": {{(amp ? "true" : "false")}}, "hosts": {}, "languages": ["en"] }""");

    private static (GatewaySeoAmp Source, Gateway Gateway) Source(Func<HttpRequestMessage, HttpResponseMessage> answer, string apiBaseUrl = "http://gateway:5080")
    {
        var gateway = new Gateway(answer);
        return (new GatewaySeoAmp(gateway, new TestTenant("acme"), Options.Create(new DynamicFieldsOptions { ApiBaseUrl = apiBaseUrl })), gateway);
    }

    [Fact]
    public async Task Module_seo_is_asked_through_the_gateway_for_the_tenant()
    {
        var (source, gateway) = Source(_ => Settings(amp: false));

        (await source.ReadAsync(Ct)).ShouldBe(SeoAmp.Of(false));

        var call = gateway.Calls.ShouldHaveSingleItem();
        call.RequestUri.ShouldBe(new Uri("http://gateway:5080/api/seo/site/settings.json"));
        call.Headers.GetValues("X-Tenant").ShouldBe(["acme"]);
        (await Source(_ => Settings(amp: true)).Source.ReadAsync(Ct)).ShouldBe(SeoAmp.Of(true));
    }

    [Fact]
    public async Task A_404_or_no_gateway_is_module_seo_absent()
    {
        (await Source(_ => new HttpResponseMessage(HttpStatusCode.NotFound)).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Absent);

        var (none, gateway) = Source(_ => Settings(amp: false), apiBaseUrl: "");
        (await none.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Absent);
        gateway.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Errors_and_odd_answers_are_failures()
    {
        (await Source(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Failed);
        (await Source(_ => throw new HttpRequestException("No route to host.")).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Failed);
        (await Source(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>sign in</html>") }).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Failed);
        (await Source(_ => Json("""{ "version": 1 }""")).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Failed);
        (await Source(_ => Json("""{ "amp": "no" }""")).Source.ReadAsync(Ct)).State.ShouldBe(SeoAmpState.Failed);
    }

    private sealed class Answers(params SeoAmp[] answers) : ISeoAmpSource
    {
        private int _next;
        public int Asked => _next;
        public Task<SeoAmp> ReadAsync(CancellationToken ct) => Task.FromResult(answers[Math.Min(_next++, answers.Length - 1)]);
    }

    private static TenantAmp Amp(ISeoAmpSource seo, TenantAmpCache cache, TestClock clock) => new(seo, cache, clock, NullLoggerFactory.Instance);

    [Fact]
    public async Task An_answer_is_kept_a_minute_per_tenant()
    {
        var seo = new Answers(SeoAmp.Of(false), SeoAmp.Of(true));
        var (cache, clock) = (new TenantAmpCache(), new TestClock());

        (await Amp(seo, cache, clock).OnAsync("acme", Ct)).ShouldBeFalse();
        (await Amp(seo, cache, clock).OnAsync("acme", Ct)).ShouldBeFalse();
        seo.Asked.ShouldBe(1);

        clock.Advance(TenantAmp.Lifetime);
        (await Amp(seo, cache, clock).OnAsync("acme", Ct)).ShouldBeTrue();
        seo.Asked.ShouldBe(2);
    }

    [Fact]
    public async Task Without_module_seo_amp_counts_as_on()
    {
        var clock = new TestClock();
        (await Amp(new Answers(SeoAmp.Absent), new TenantAmpCache(), clock).OnAsync("acme", Ct)).ShouldBeTrue();
        (await Amp(new Answers(SeoAmp.Failed), new TenantAmpCache(), clock).OnAsync("acme", Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task When_module_seo_stops_answering_its_last_answer_holds()
    {
        var seo = new Answers(SeoAmp.Of(false), SeoAmp.Failed);
        var (cache, clock) = (new TenantAmpCache(), new TestClock());

        (await Amp(seo, cache, clock).OnAsync("acme", Ct)).ShouldBeFalse();
        clock.Advance(TenantAmp.Lifetime);
        (await Amp(seo, cache, clock).OnAsync("acme", Ct)).ShouldBeFalse();
        seo.Asked.ShouldBe(2);
    }
}
