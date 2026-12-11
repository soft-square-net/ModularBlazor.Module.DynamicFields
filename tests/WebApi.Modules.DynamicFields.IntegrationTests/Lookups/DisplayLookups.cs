using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;
using soft.square.net.DynamicFields.Contracts;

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

    private async Task DisplayAsync(FieldSnapshot field, string key, string titleJson, bool publish = true, string tenant = "acme",
        string author = "u1", IReadOnlyList<string>? tags = null, string? previewAssetId = null, bool amp = false)
    {
        await using var context = _database.For(tenant);
        var draft = Draft(titleJson) with { Tags = tags, PreviewAssetId = previewAssetId };
        if (amp) draft = draft with { Trees = draft.Trees with { Amp = draft.Trees.Default } };
        var display = FieldDisplay.Create(DisplayRules.Check(field.Key, key, draft, [field]), author, Now);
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

    private (DynamicFieldsDbContext Context, IServiceProvider Services) Request(string? user = null)
    {
        var context = _database.For("acme");
        var services = new ServiceCollection().AddSingleton(context);
        if (user is not null)
        {
            var access = Substitute.For<IAccessScopes>();
            access.UserId.Returns(user);
            services.AddSingleton(access);
        }
        return (context, services.BuildServiceProvider());
    }

    private static RecordedLookup<DisplayTagRow> TagLookup()
    {
        var builder = new RecordingLookupBuilder();
        new DynamicFieldsLookups().Register(builder);
        return builder.Get<DisplayTagRow>(DynamicFieldsLookups.DisplayTags);
    }

    private const string Preview = "0f8fad5b-d9cb-469f-a165-70867728950e";

    /// <summary>The template library's displays: a starter, the tenant's, the designer's own published and draft ones.</summary>
    private async Task SeedLibraryAsync()
    {
        var image = await FieldAsync("block.image");
        await DisplayAsync(image, "card", """{ "en": "Card", "ar": "بطاقة" }""", author: DisplayOrigins.StarterAuthor, tags: ["photo"], amp: true);
        await DisplayAsync(image, "wide", """{ "ar": "عريضة" }""", tags: ["long-read", "photo"], previewAssetId: Preview);
        await DisplayAsync(image, "mine", """{ "ar": "قالبي" }""", author: "designer-1", tags: ["long-read-x"]);
        await DisplayAsync(image, "my-draft", """{ "ar": "مسودتي", "en": "My draft" }""", publish: false, author: "designer-1", tags: ["draft"]);
        await DisplayAsync(image, "their-draft", """{ "en": "Theirs" }""", publish: false, author: "someone-else");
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
        var quote = Lookup().ColumnsOf(services)["block.quote/card"];
        quote["Key"].ShouldBe("card");
        quote["Field"].ShouldBe("block.quote");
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

    [Fact]
    public async Task TheLibraryColumnsComeWithEachDisplayAndTheCallersOwnDraft()
    {
        await SeedLibraryAsync();
        var (context, services) = Request("designer-1");
        await using var _ = context;

        var columns = Lookup().ColumnsOf(services);
        columns.Keys.ShouldBe(["block.image/card", "block.image/mine", "block.image/my-draft", "block.image/wide"], ignoreOrder: true);
        columns["block.image/card"].ShouldBe(new Dictionary<string, object?>
        {
            ["Key"] = "card", ["Field"] = "block.image", ["Tags"] = "|photo|", ["Views"] = "|default|amp|", ["AmpReady"] = true,
            ["Origin"] = "starter", ["PreviewUrl"] = null, ["Published"] = true
        });
        columns["block.image/wide"]["Origin"].ShouldBe("tenant");
        columns["block.image/wide"]["PreviewUrl"].ShouldBe($"/api/storage/public/acme/{Preview}/preview");
        columns["block.image/wide"]["AmpReady"].ShouldBe(false);
        columns["block.image/mine"]["Origin"].ShouldBe("mine");
        columns["block.image/my-draft"]["Published"].ShouldBe(false);
        columns["block.image/my-draft"]["Origin"].ShouldBe("mine");
    }

    [Fact]
    public async Task WithoutACallerNoDraftIsListed()
    {
        await SeedLibraryAsync();
        var (context, services) = Request();
        await using var _ = context;

        Lookup().Search(services).Select(i => i.Key).ShouldBe(["block.image/card", "block.image/mine", "block.image/wide"]);
    }

    [Fact]
    public async Task TheLibraryFiltersRunInTheDatabase()
    {
        await SeedLibraryAsync();
        var (context, services) = Request("designer-1");
        await using var _ = context;
        var lookup = Lookup();

        // An exact tag is |tag|, so long-read does not match long-read-x.
        lookup.Search(services, containsFilters: new Dictionary<string, string> { ["Tags"] = "|long-read|" }).Select(i => i.Key).ShouldBe(["block.image/wide"]);
        lookup.Search(services, containsFilters: new Dictionary<string, string> { ["Views"] = "|amp|" }).Select(i => i.Key).ShouldBe(["block.image/card"]);
        lookup.Search(services, eq: new Dictionary<string, object> { ["AmpReady"] = true }).Select(i => i.Key).ShouldBe(["block.image/card"]);
        lookup.Search(services, eq: new Dictionary<string, object> { ["Origin"] = "mine" }).Select(i => i.Key)
            .ShouldBe(["block.image/mine", "block.image/my-draft"]);
        lookup.Search(services, eq: new Dictionary<string, object> { ["Origin"] = "starter" }).Select(i => i.Key).ShouldBe(["block.image/card"]);
        lookup.Search(services, eq: new Dictionary<string, object> { ["Published"] = false }).Select(i => i.Key).ShouldBe(["block.image/my-draft"]);
        lookup.Search(services, eq: new Dictionary<string, object> { ["Field"] = "block.image" }).Count.ShouldBe(4);
        // Tags are searched too.
        lookup.Search(services, q: "long-read").Select(i => i.Key).ShouldBe(["block.image/mine", "block.image/wide"]);
    }

    [Fact]
    public async Task TheArabicTitleWinsInTheArabicUi()
    {
        await SeedLibraryAsync();
        var (context, services) = Request("designer-1");
        await using var _ = context;

        Lookup().ResolveIn(services, "ar", "block.image/my-draft", "block.image/card")
            .ShouldBe([("block.image/card", "بطاقة"), ("block.image/my-draft", "مسودتي")], ignoreOrder: true);
        Lookup().ResolveIn(services, "en", "block.image/my-draft").ShouldBe([("block.image/my-draft", "My draft")]);
    }

    [Fact]
    public async Task DisplayTagsListTheTagsOfTheListedDisplays()
    {
        await SeedLibraryAsync();
        var (context, services) = Request("designer-1");
        await using var _ = context;

        TagLookup().Search(services).Select(t => t.Key).ShouldBe(["draft", "long-read", "long-read-x", "photo"]);
        // Someone else's draft is not listed, so its tags are not either; nor are the caller's drafts without a caller.
        var (anonymousContext, anonymous) = Request();
        await using var __ = anonymousContext;
        TagLookup().Search(anonymous).Select(t => t.Key).ShouldBe(["long-read", "long-read-x", "photo"]);
    }
}
