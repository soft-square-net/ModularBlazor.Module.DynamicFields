using System.Net;
using System.Text;
using System.Text.Json;
using soft.square.net.DynamicFields.Rendering.Catalog;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// <see cref="HttpRenderCatalogSource"/> tells "no such field" (404 → null) from "DynamicFields is unavailable"
/// (anything else → <see cref="HttpRequestException"/> with the status code), so callers such as Seo's publish check
/// give the right reason.
/// </summary>
public class HttpRenderCatalogSourceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Each test uses its own tenant, because the source's cache is static.
    private static HttpRenderCatalogSource Source(StatusHandler handler)
    {
        var tenant = $"status-{Guid.NewGuid():N}";
        return new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/") }, () => tenant);
    }

    [Fact]
    public async Task A_404_means_no_field()
    {
        var handler = new StatusHandler(HttpStatusCode.NotFound);

        (await Source(handler).FieldAsync("post.news", 2, Ct)).ShouldBeNull();
        handler.Calls.ShouldBe(1);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Any_other_failure_throws_with_the_status_code(HttpStatusCode status)
    {
        var e = await Should.ThrowAsync<HttpRequestException>(() => Source(new StatusHandler(status)).FieldAsync("post.news", 2, Ct));

        e.StatusCode.ShouldBe(status);
        e.Message.ShouldContain(((int)status).ToString());
    }

    [Fact]
    public async Task A_success_returns_the_field_and_caches_a_published_version()
    {
        var field = TestData.Field("block.image");
        var body = JsonSerializer.Serialize(new { field }, RenderJson.Options);
        var handler = new StatusHandler(HttpStatusCode.OK, body);
        var source = Source(handler);

        (await source.FieldAsync(field.Key, field.Version, Ct)).ShouldNotBeNull().Key.ShouldBe(field.Key);
        (await source.FieldAsync(field.Key, field.Version, Ct)).ShouldNotBeNull();
        handler.Calls.ShouldBe(1, "published field versions are cached");
    }

    [Fact]
    public async Task A_404_on_resolve_gives_no_answers()
    {
        var answers = await Source(new StatusHandler(HttpStatusCode.NotFound)).ResolveAsync([new("post.news", 2, "full")], Ct);

        answers.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public async Task A_failed_resolve_throws_with_the_status_code(HttpStatusCode status)
    {
        var e = await Should.ThrowAsync<HttpRequestException>(
            () => Source(new StatusHandler(status)).ResolveAsync([new("post.news", 2, "full")], Ct));

        e.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task The_loader_lets_an_unavailable_dynamicfields_surface()
    {
        var loader = new RenderCatalogLoader(Source(new StatusHandler(HttpStatusCode.ServiceUnavailable)));

        var e = await Should.ThrowAsync<HttpRequestException>(() => loader.LoadAsync(TestData.News("en"), "full", Device.Default, Ct));
        e.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    private sealed class StatusHandler(HttpStatusCode status, string body = "{}") : HttpMessageHandler
    {
        public int Calls;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }
    }
}
