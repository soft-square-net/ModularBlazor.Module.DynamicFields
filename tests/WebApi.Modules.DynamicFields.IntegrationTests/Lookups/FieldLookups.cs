using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Lookups;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Lookups;

/// <summary>
/// <c>dynamicfields.post-kinds</c> and <c>dynamicfields.fields</c> on a real database: the declared source, fixed filter,
/// filters, search, order and key resolution translate to SQL, keep to the tenant and list published fields only.
/// </summary>
public sealed class FieldLookups : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static FieldDraft Block(string title, string type = "ImageObject") => new(
        title, type, CanBeRoot: false,
        [new FieldProperty("asset", "Image", PropertyKind.Asset, Required: true, SchemaProperty: "contentUrl")], [], []);

    private static FieldDraft Root(string title, string prefix, string type = "NewsArticle") => new(
        title, type, CanBeRoot: true,
        [new FieldProperty("headline", "Headline", PropertyKind.Text, Required: true, SchemaProperty: "headline")], [], [],
        UrlPrefix: prefix);

    private async Task AddAsync(string key, FieldDraft draft, bool publish = true, string tenant = "acme")
    {
        await using var context = _database.For(tenant);
        var field = FieldDefinition.Create(key, draft, "author-1", Now);
        if (publish) field.Publish(new Dictionary<string, int>(), "editor-1", Now);
        await new EfRepository<FieldDefinition>(context).AddAsync(field, Ct);
    }

    private async Task EditAsync(string key, FieldDraft draft, bool publish)
    {
        await using var context = _database.For("acme");
        var fields = new EfRepository<FieldDefinition>(context);
        var field = (await fields.FirstOrDefaultAsync(new FieldByKeySpec(key), Ct))!;
        field.EditDraft(draft, Now);
        if (publish) field.Publish(new Dictionary<string, int>(), "editor-1", Now);
        await fields.UpdateAsync(field, Ct);
    }

    private async Task SeedAsync()
    {
        await AddAsync("block.image", Block("Image"));
        await AddAsync("block.video", Block("Video", "VideoObject"));
        await AddAsync("post.news", Root("News", "news"));
        await AddAsync("post.opinion", Root("Opinion", "opinion", "OpinionNewsArticle"));
        await AddAsync("block.quote", Block("Quote", "Quotation"), publish: false); // a draft only: not listed
        await AddAsync("post.theirs", Root("Their news", "news"), tenant: "other"); // another tenant's
    }

    private static (DynamicFieldsDbContext Context, IServiceProvider Services) Request(DynamicFieldsDatabase database)
    {
        var context = database.For("acme");
        return (context, new ServiceCollection().AddSingleton(context).BuildServiceProvider());
    }

    private static RecordedLookup<FieldLookupRow> Lookup(string name)
    {
        var builder = new RecordingLookupBuilder();
        new DynamicFieldsLookups().Register(builder);
        return builder.Get<FieldLookupRow>(name);
    }

    [Fact]
    public async Task PostKindsAreTheTenantsPublishedRootsByTitle()
    {
        await SeedAsync();
        var (context, services) = Request(_database);
        await using var _ = context;
        var kinds = Lookup(DynamicFieldsLookups.PostKinds);

        kinds.Search(services).ShouldBe([("post.news", "News"), ("post.opinion", "Opinion")]);
        var columns = kinds.ColumnsOf(services);
        columns["post.news"]["UrlPrefix"].ShouldBe("news");
        columns["post.opinion"]["SchemaType"].ShouldBe("OpinionNewsArticle");
    }

    [Fact]
    public async Task PostKindsSearchTitleAndKeyAndFilterOnType()
    {
        await SeedAsync();
        var (context, services) = Request(_database);
        await using var _ = context;
        var kinds = Lookup(DynamicFieldsLookups.PostKinds);

        kinds.Search(services, q: "Opin").ShouldBe([("post.opinion", "Opinion")]);
        kinds.Search(services, q: "post.ne").ShouldBe([("post.news", "News")]);
        kinds.Search(services, eq: new Dictionary<string, object> { ["SchemaType"] = "NewsArticle" }).ShouldBe([("post.news", "News")]);
    }

    [Fact]
    public async Task FieldsListEveryPublishedFieldAndFilterRootsFromBlocks()
    {
        await SeedAsync();
        var (context, services) = Request(_database);
        await using var _ = context;
        var fields = Lookup(DynamicFieldsLookups.Fields);

        fields.Search(services).Select(i => i.Key).ShouldBe(["block.image", "post.news", "post.opinion", "block.video"]);
        fields.Search(services, eq: new Dictionary<string, object> { ["Root"] = true }).Select(i => i.Key).ShouldBe(["post.news", "post.opinion"]);
        fields.Search(services, eq: new Dictionary<string, object> { ["Root"] = false }).Select(i => i.Key).ShouldBe(["block.image", "block.video"]);
        fields.Search(services, eq: new Dictionary<string, object> { ["SchemaType"] = "VideoObject" }).ShouldBe([("block.video", "Video")]);
        fields.Search(services, q: "vid").ShouldBe([("block.video", "Video")]);
        fields.ColumnsOf(services)["block.image"]["LatestVersion"].ShouldBe(1);
    }

    [Fact]
    public async Task KeysResolveToTheirTitleWithinTheTenant()
    {
        await SeedAsync();
        var (context, services) = Request(_database);
        await using var _ = context;

        Lookup(DynamicFieldsLookups.PostKinds).Resolve(services, "post.news", "post.theirs", "block.image", "post.none")
            .ShouldBe([("post.news", "News")]);
        Lookup(DynamicFieldsLookups.Fields).Resolve(services, "block.image", "block.quote", "post.theirs")
            .ShouldBe([("block.image", "Image")]);
    }

    [Fact]
    public async Task ANewVersionIsReflectedAndAFormerKindStillResolvesAsAField()
    {
        await SeedAsync();
        // post.opinion is published again as a block: it is no kind of post any more.
        await EditAsync("post.opinion", Block("Opinion block", "Article"), publish: true);

        var (context, services) = Request(_database);
        await using var _ = context;
        var kinds = Lookup(DynamicFieldsLookups.PostKinds);
        var fields = Lookup(DynamicFieldsLookups.Fields);

        kinds.Search(services).Select(i => i.Key).ShouldBe(["post.news"]);
        fields.Resolve(services, "post.opinion").ShouldBe([("post.opinion", "Opinion block")]);
        fields.ColumnsOf(services)["post.opinion"]["LatestVersion"].ShouldBe(2);
    }

    [Fact]
    public async Task APendingDraftKeepsTheFieldListed()
    {
        await SeedAsync();
        await EditAsync("post.news", Root("News (new)", "news"), publish: false);

        var (context, services) = Request(_database);
        await using var _ = context;

        Lookup(DynamicFieldsLookups.PostKinds).Resolve(services, "post.news").ShouldHaveSingleItem().Key.ShouldBe("post.news");
        Lookup(DynamicFieldsLookups.PostKinds).ColumnsOf(services)["post.news"]["UrlPrefix"].ShouldBe("news");
    }
}
