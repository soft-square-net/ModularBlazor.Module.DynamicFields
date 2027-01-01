using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidateNode;
using soft.square.net.DynamicFields.Contracts;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Http;

/// <summary>
/// The issues of <c>POST /content/validate</c> and <c>/content/validate-node</c> over HTTP, in the caller's language: the
/// real handlers on a real database, behind request localization set up as the platform's (ar by default, ar and en;
/// Accept-Language picks). The message follows the language; code and args do not.
/// </summary>
public sealed class IssueLanguage : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using (var context = _database.For("acme"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var draft = new FieldDraft("News post", "NewsArticle", CanBeRoot: true,
                [new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline", MaxLength: 10)],
                [], [], UrlPrefix: "news");
            var field = await fields.AddAsync(FieldDefinition.Create("post.news", draft, "author-1", Now), Ct);
            field.Publish(new Dictionary<string, int>(), "editor-1", Now);
            await fields.UpdateAsync(field, Ct);
        }

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        _app = builder.Build();
        _app.UseRequestLocalization(o =>
        {
            var cultures = new[] { new CultureInfo("ar"), new CultureInfo("en") };
            o.DefaultRequestCulture = new RequestCulture("ar");
            o.SupportedCultures = o.SupportedUICultures = cultures;
            o.RequestCultureProviders = [new QueryStringRequestCultureProvider(), new AcceptLanguageHeaderRequestCultureProvider()];
        });
        _app.MapPost("/content/validate", async (ContentTree tree, CancellationToken ct) =>
        {
            await using var context = _database.For("acme");
            var result = await Handler(context, (f, l, u, v, t) => new ValidateContentHandler(f, l, u, v, t)).Handle(new ValidateContentQuery(tree.Root), ct);
            return Results.Ok(result.Value);
        });
        _app.MapPost("/content/validate-node", async (NodeValues node, CancellationToken ct) =>
        {
            await using var context = _database.For("acme");
            var result = await Handler(context, (f, l, u, v, t) => new ValidateNodeHandler(f, l, u, v, t))
                .Handle(new ValidateNodeQuery(node.Field, node.FieldVersion, node.Content, node.Style), ct);
            return result.IsSuccess ? Results.Ok(result.Value) : Results.NotFound(string.Join(" ", result.Errors));
        });
        await _app.StartAsync(Ct);
        _http = _app.GetTestClient();
    }

    private static T Handler<T>(Infrastructure.Data.DynamicFieldsDbContext context,
        Func<IReadRepository<FieldDefinition>, ILookupClient, Contracts.Security.IUserNames, IContentValidator, ITenantContext, T> make) =>
        make(new EfRepository<FieldDefinition>(context), Substitute.For<ILookupClient>(), Substitute.For<Contracts.Security.IUserNames>(),
            new SchemaContentValidator(), new Acme());

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _app.DisposeAsync();
        _database.Dispose();
    }

    private sealed class Acme : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new("acme", "acme", TenantStatus.Active, [], "", "");
        public string? ResolvedBy => "test";
    }

    private const string TooLong = """{ "field": "post.news", "fieldVersion": 1, "content": { "headline": "far too long a headline", "x": 1 }, "style": {} }""";

    [Theory]
    [InlineData("en", "Headline has at most 10 characters.", "'post.news' has no value 'x'.")]
    [InlineData("ar", "«Headline» من 10 حرفاً على الأكثر.", "ليس للحقل «post.news» قيمة «x».")]
    [InlineData("ar-EG,ar;q=0.9", "«Headline» من 10 حرفاً على الأكثر.", "ليس للحقل «post.news» قيمة «x».")]
    [InlineData(null, "«Headline» من 10 حرفاً على الأكثر.", "ليس للحقل «post.news» قيمة «x».")] // the platform's default is Arabic
    [InlineData("fr", "«Headline» من 10 حرفاً على الأكثر.", "ليس للحقل «post.news» قيمة «x».")] // not supported: the default
    public async Task ValidateNodeAnswersInTheCallersLanguage(string? language, string tooLong, string unknown)
    {
        var issues = await IssuesAsync("/content/validate-node", TooLong, language);

        issues.ShouldContain(i => i.Path == "/content/headline" && i.Code == "max-length" && i.Message == tooLong
            && i.Args!["label"] == "Headline" && i.Args["max"] == "10");
        issues.ShouldContain(i => i.Path == "/content/x" && i.Code == "unknown-value" && i.Message == unknown
            && i.Args!["field"] == "post.news" && i.Args["name"] == "x");
    }

    [Theory]
    [InlineData("en", "Headline is required.")]
    [InlineData("ar", "«Headline» مطلوب.")]
    public async Task ValidateAnswersInTheCallersLanguage(string language, string required)
    {
        var tree = """{ "root": { "field": "post.news", "fieldVersion": 1, "content": {}, "style": {} } }""";

        var issues = await IssuesAsync("/content/validate", tree, language);

        var issue = issues.ShouldHaveSingleItem();
        issue.ShouldSatisfyAllConditions(
            () => issue.Path.ShouldBe("/content/headline"),
            () => issue.Code.ShouldBe("required"),
            () => issue.Message.ShouldBe(required));
    }

    [Fact]
    public async Task AnOldClientReadsPathAndMessageAsBefore()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/content/validate-node") { Content = new StringContent(TooLong, System.Text.Encoding.UTF8, "application/json") };
        request.Headers.AcceptLanguage.ParseAdd("en");
        using var response = await _http.SendAsync(request, Ct);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));

        body.RootElement.GetProperty("valid").GetBoolean().ShouldBeFalse();
        var first = body.RootElement.GetProperty("issues")[0];
        first.GetProperty("path").GetString().ShouldNotBeNullOrEmpty();
        first.GetProperty("message").GetString().ShouldNotBeNullOrEmpty();
        first.GetProperty("code").GetString().ShouldNotBeNullOrEmpty();
        first.GetProperty("args").ValueKind.ShouldBe(JsonValueKind.Object);
        body.RootElement.GetProperty("warnings").ValueKind.ShouldBe(JsonValueKind.Array);
    }

    private sealed record Report(bool Valid, List<ContentIssue> Issues, List<ContentIssue> Warnings);

    private async Task<List<ContentIssue>> IssuesAsync(string path, string json, string? language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        if (language is not null) request.Headers.AcceptLanguage.ParseAdd(language);
        using var response = await _http.SendAsync(request, Ct);
        response.EnsureSuccessStatusCode();
        var report = await response.Content.ReadFromJsonAsync<Report>(JsonSerializerOptions.Web, Ct);
        return report!.Issues;
    }
}
