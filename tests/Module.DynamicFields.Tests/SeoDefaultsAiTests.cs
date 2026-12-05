using System.Net;
using System.Text;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.Module.DynamicFields.Builder;

namespace soft.square.net.Module.DynamicFields.Tests;

/// <summary>The builder's "Suggest with AI" for a kind's templates (W9 P2), over Module.Ai's routes as JSON only.</summary>
public sealed class SeoDefaultsAiTests : BunitContext
{
    private readonly List<string> _asked = [];

    private void Serve(Func<HttpRequestMessage, HttpResponseMessage> answer)
    {
        Services.AddLocalization();
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(new Handler(r => { _asked.Add($"{r.Method} {r.RequestUri!.PathAndQuery}"); return answer(r); }))
        {
            BaseAddress = new Uri("https://gateway.test/")
        });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    private static HttpResponseMessage Ok(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    [Fact]
    public void Hidden_when_Ai_is_not_there()
    {
        Serve(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
        Render<SeoDefaultsAi>(p => p.Add(x => x.Kind, "post.news")).Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void Proposals_are_used_into_the_form_one_by_one()
    {
        Serve(r => r.RequestUri!.AbsolutePath switch
        {
            "/api/ai/seo-defaults/availability" => Ok("""{ "available": true }"""),
            "/api/ai/seo-defaults/suggest" => Ok("""{ "jobId": "j1" }""", HttpStatusCode.Accepted),
            "/api/ai/jobs/j1" => Ok("""{ "status": "done" }"""),
            "/api/ai/jobs/j1/result" => Ok("""
                { "patches": [ { "target": "seoDefaults", "rationale": "Short and clear.",
                  "seoDefaults": { "kind": "post.news", "kindVersion": 2, "templates": [
                    { "template": "title", "current": "{headline}", "value": "{headline} | {site}" },
                    { "template": "shareTitle", "current": null, "value": "{headline}" } ] } } ] }
                """),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        });
        var used = new List<(string, string)>();
        var cut = Render<SeoDefaultsAi>(p => p
            .Add(x => x.Kind, "post.news")
            .Add(x => x.Current, () => new Dictionary<string, string?> { ["title"] = "{headline}" })
            .Add(x => x.OnUse, ((string, string) u) => used.Add(u)));

        cut.WaitForElement("section.df-seo-ai button").Click();
        cut.WaitForAssertion(() => cut.FindAll("li").Count.ShouldBe(2), TimeSpan.FromSeconds(5));
        cut.WaitForAssertion(() => cut.Markup.ShouldNotContain("Suggesting…"), TimeSpan.FromSeconds(5));
        cut.Markup.ShouldContain("Short and clear.");
        _asked.ShouldContain("POST /api/ai/seo-defaults/suggest");

        cut.Find("li button").Click();
        used.ShouldBe([("title", "{headline} | {site}")]);
        cut.FindAll("li").Count.ShouldBe(1);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
    }
}
