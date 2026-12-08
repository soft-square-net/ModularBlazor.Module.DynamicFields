using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Lookups;

/// <summary>
/// <c>dynamicfields.displays</c> on a real database: published displays of published fields, keyed
/// <c>{field}/{display}</c>, listed under their field (<c>?parent=</c>), with Arabic and English text from the columns
/// publishing keeps, searched, resolved by key and kept to the tenant.
/// </summary>
public sealed class DisplayLookups : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static DisplayDraft Draft(string titleJson) => JsonSerializer.Deserialize<DisplayDraft>($$"""
        { "title": {{titleJson}}, "trees": { "default": { "kind": "text", "text": { "en": "Hello" } } } }
        """, DisplayJson.Options)!;

    private async Task<FieldSnapshot> FieldAsync(string key, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var field = FieldDefinition.Create(key, StarterFields.Find(key)!.Draft, "u1", Now);
        var snapshot = field.Publish(new Dictionary<string, int>(), "u1", Now).Snapshot;
        await new EfRepository<FieldDefinition>(context).AddAsync(field, Ct);
        return snapshot;
    }

    private async Task DisplayAsync(FieldSnapshot field, string key, string titleJson, bool publish = true, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var display = FieldDisplay.Create(DisplayRules.Check(field.Key, key, Draft(titleJson), [field]), "u1", Now);
        if (publish) display.Publish(DisplayRules.Check(field.Key, key, display.Draft, [field], publishing: true), "u1", Now);
        await new EfRepository<FieldDisplay>(context).AddAsync(display, Ct);
    }

    private async Task SeedAsync()
    {
        var image = await FieldAsync("block.image");
        var quote = await FieldAsync("block.quote");
        await DisplayAsync(image, "card", """{ "en": "Card", "ar": "بطاقة" }""");
        await DisplayAsync(image, "teaser", """{ "en": "Teaser" }""");
        await DisplayAsync(image, "draft-only", """{ "en": "Not yet" }""", publish: false);
        await DisplayAsync(quote, "card", """{ "ar": "اقتباس" }""");
        var theirs = await FieldAsync("block.image", "other");
        await DisplayAsync(theirs, "card", """{ "en": "Their card" }""", tenant: "other");
    }

    private (DynamicFieldsDbContext Context, IServiceProvider Services) Request()
    {
        var context = _database.For("acme");
        return (context, new ServiceCollection().AddSingleton(context).BuildServiceProvider());
    }

    private static RecordedLookup<DisplayLookupRow> Lookup()
    {
        var builder = new RecordingLookupBuilder();
        new DynamicFieldsLookups().Register(builder);
        return builder.Get<DisplayLookupRow>(DynamicFieldsLookups.Displays);
    }

    [Fact]
    public async Task ListsTheTenantsPublishedDisplaysInArabicFirst()
    {
        await SeedAsync();
        var (context, services) = Request();
        await using var _ = context;

        Lookup().Search(services).ShouldBe(
            [("block.image/card", "بطاقة"), ("block.quote/card", "اقتباس"), ("block.image/teaser", "Teaser")]);
    }

    [Fact]
    public async Task EnglishTextPrefersEnglish()
    {
        await SeedAsync();
        var (context, services) = Request();
        await using var _ = context;

        Lookup().Search(services, culture: "en").ShouldBe(
            [("block.image/card", "Card"), ("block.quote/card", "اقتباس"), ("block.image/teaser", "Teaser")]);
        Lookup().Search(services, culture: "ar").First().ShouldBe(("block.image/card", "بطاقة"));
    }

    [Fact]
    public async Task AParentListsOneFieldsDisplays()
    {
        await SeedAsync();
        var (context, services) = Request();
        await using var _ = context;

        Lookup().Search(services, parent: "block.image").Select(i => i.Key).ShouldBe(["block.image/card", "block.image/teaser"]);
        Lookup().Search(services, parent: "block.quote").Select(i => i.Key).ShouldBe(["block.quote/card"]);
        Lookup().ColumnsOf(services)["block.quote/card"].ShouldBe(new Dictionary<string, object?> { ["Key"] = "card", ["Field"] = "block.quote" });
    }

    [Fact]
    public async Task SearchesBothTitlesAndTheKey()
    {
        await SeedAsync();
        var (context, services) = Request();
        await using var _ = context;

        Lookup().Search(services, q: "Teas").Select(i => i.Key).ShouldBe(["block.image/teaser"]);
        Lookup().Search(services, q: "اقتباس").Select(i => i.Key).ShouldBe(["block.quote/card"]);
        Lookup().Search(services, q: "card").Select(i => i.Key).ShouldBe(["block.image/card", "block.quote/card"]);
    }

    [Fact]
    public async Task KeysResolveWithinTheTenantAndADeletedDisplayIsGone()
    {
        await SeedAsync();
        await using (var context = _database.For("acme"))
        {
            var displays = new EfRepository<FieldDisplay>(context);
            await displays.DeleteAsync((await displays.FirstOrDefaultAsync(new DisplayByKeySpec("block.image", "teaser"), Ct))!, Ct);
        }

        var (request, services) = Request();
        await using var _ = request;

        Lookup().Resolve(services, "block.image/card", "block.image/draft-only", "block.image/teaser", "nonsense")
            .ShouldBe([("block.image/card", "بطاقة")]);
    }
}
