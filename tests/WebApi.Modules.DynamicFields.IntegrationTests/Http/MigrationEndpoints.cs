using System.Globalization;
using Ardalis.Result;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Migration;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Http;

/// <summary>
/// <c>POST /fields/{key}/migration/check</c> and <c>/migration/dry-run</c> over HTTP (proposal #22): the real handlers on
/// a real database, the bodies as JSON as a client sends them (the wire types of DynamicFields.Contracts), in the
/// caller's language (Arabic by default, as the platform's).
/// </summary>
public sealed class MigrationEndpoints : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private WebApplication _app = null!;
    private HttpClient _http = null!;
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async ValueTask InitializeAsync()
    {
        await using (var context = _database.For("acme"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var v1 = new FieldDraft("Quote", "Quotation", false,
                [new FieldProperty("text", "Quotation", PropertyKind.Text, Required: true), new FieldProperty("saidBy", "Said by", PropertyKind.Text)], [], []);
            var field = await fields.AddAsync(FieldDefinition.Create("block.quote", v1, "author-1", Now), Ct);
            field.Publish(new Dictionary<string, int>(), "editor-1", Now);
            field.EditDraft(v1 with
            {
                Properties = [v1.Properties[0], new FieldProperty("author", "Author", PropertyKind.Text, Required: true, MaxLength: 5)]
            }, Now);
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
            o.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
        });
        var fieldsGroup = _app.MapGroup("/fields");
        fieldsGroup.MapPost("/{key}/migration/check", async (string key, FieldMigrationSpec spec, string? to, CancellationToken ct) =>
        {
            await using var context = _database.For("acme");
            var result = await new CheckFieldMigrationHandler(new EfRepository<FieldDefinition>(context)).Handle(new CheckFieldMigrationQuery(key, spec, to), ct);
            return Answer(result);
        });
        fieldsGroup.MapPost("/{key}/migration/dry-run", async (string key, MigrationDryRun request, string? to, CancellationToken ct) =>
        {
            await using var context = _database.For("acme");
            var result = await new DryRunFieldMigrationHandler(new EfRepository<FieldDefinition>(context), new SchemaContentValidator(), new Acme())
                .Handle(new DryRunFieldMigrationQuery(key, request, to), ct);
            return Answer(result);
        });
        await _app.StartAsync(Ct);
        _http = _app.GetTestClient();
    }

    private static Microsoft.AspNetCore.Http.IResult Answer<T>(Result<T> result) => result.Status switch
    {
        ResultStatus.Ok => Results.Ok(result.Value),
        ResultStatus.NotFound => Results.NotFound(),
        _ => Results.BadRequest(string.Join(" ", result.ValidationErrors.Select(e => e.ErrorMessage)))
    };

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

    private async Task<HttpResponseMessage> PostAsync(string path, string json, string? language = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
        if (language is not null) request.Headers.AcceptLanguage.ParseAdd(language);
        return await _http.SendAsync(request, Ct);
    }

    private const string Rename = """{ "fromVersion": 1, "ops": [ { "op": "rename", "from": "saidBy", "to": "author" } ] }""";

    [Fact]
    public async Task CheckAnswersWithAContentReport()
    {
        using var response = await PostAsync("/fields/block.quote/migration/check", Rename, "en");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = (await response.Content.ReadFromJsonAsync<ContentReport>(Web, Ct))!;
        report.Valid.ShouldBeTrue();
        // Author is required, but saidBy was optional.
        var warning = report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe("migration-may-be-missing");
        warning.Message.ShouldBe("Author is required, but 'saidBy' it comes from is optional: add a setDefault after it.");
    }

    [Theory]
    [InlineData("en", "'saidBy' is not in the new version: drop it or move it.")]
    [InlineData(null, "«saidBy» ليست في الإصدار الجديد: احذفها أو انقلها.")]
    public async Task CheckReportsErrorsInTheCallersLanguage(string? language, string leftOver)
    {
        using var response = await PostAsync("/fields/block.quote/migration/check", """{ "fromVersion": 1, "ops": [] }""", language);
        var report = (await response.Content.ReadFromJsonAsync<ContentReport>(Web, Ct))!;
        report.Valid.ShouldBeFalse();
        report.Issues.ShouldContain(i => i.Code == "migration-left-over" && i.Message == leftOver && i.Args!["key"] == "saidBy");
        report.Issues.ShouldContain(i => i.Code == "migration-needs-default");
    }

    [Fact]
    public async Task CheckOfAnUnknownFieldOrVersionIs404()
    {
        using var unknown = await PostAsync("/fields/block.nope/migration/check", Rename);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var version = await PostAsync("/fields/block.quote/migration/check?to=7", Rename);
        version.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var first = await PostAsync("/fields/block.quote/migration/check?to=1", Rename);
        first.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task DryRunMigratesTheSamplesAndChecksThemAgainstTheTarget()
    {
        var body = $$"""
            { "spec": {{Rename}},
              "samples": [
                { "field": "block.quote", "fieldVersion": 1, "content": { "text": "Hi", "saidBy": "Ada" }, "style": {}, "nodeId": "q1" },
                { "field": "block.quote", "fieldVersion": 1, "content": { "text": "Hi", "saidBy": "Ada Lovelace" }, "style": {} },
                { "field": "block.quote", "fieldVersion": 1, "content": { "text": "Hi" }, "style": {} } ] }
            """;
        using var response = await PostAsync("/fields/block.quote/migration/dry-run", body, "en");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = (await response.Content.ReadFromJsonAsync<MigrationDryRunReport>(Web, Ct))!;

        report.Check.Valid.ShouldBeTrue();
        report.Samples.Count.ShouldBe(3);
        report.Samples[0].Node.FieldVersion.ShouldBe(2);
        report.Samples[0].Node.NodeId.ShouldBe("q1");
        report.Samples[0].Node.Content.GetRawText().ShouldBe("""{"text":"Hi","author":"Ada"}""");
        report.Samples[0].Report.Changes.ShouldBe([new MigrationChange(0, "rename", "/content/saidBy", "/content/author")]);
        report.Samples[0].Issues.ShouldBeEmpty();
        report.Samples[1].Issues.Single().Code.ShouldBe("max-length"); // the new version allows 5 characters
        report.Samples[2].Report.Changed.ShouldBeFalse();
        report.Samples[2].Issues.Single().Code.ShouldBe("required"); // the may-be-missing warning, come true
    }

    [Fact]
    public async Task DryRunWithoutSamplesMakesOne()
    {
        using var response = await PostAsync("/fields/block.quote/migration/dry-run", $$"""{ "spec": {{Rename}} }""");
        var report = (await response.Content.ReadFromJsonAsync<MigrationDryRunReport>(Web, Ct))!;
        var sample = report.Samples.ShouldHaveSingleItem();
        sample.Node.Content.GetProperty("author").GetString().ShouldNotBeNullOrEmpty();
        sample.Report.Changed.ShouldBeTrue();
    }
}
