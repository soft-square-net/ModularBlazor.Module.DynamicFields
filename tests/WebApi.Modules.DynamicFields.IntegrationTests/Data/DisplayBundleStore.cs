using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>Display bundles through the real repository: exported from one tenant, imported into another in one save.</summary>
public sealed class DisplayBundleStore : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private async Task SeedImageAsync(string tenant)
    {
        await using var context = _database.For(tenant);
        var field = FieldDefinition.Create("block.image", StarterFields.Find("block.image")!.Draft, "u1", Now);
        field.Publish(new Dictionary<string, int>(), "u1", Now);
        await new EfRepository<FieldDefinition>(context).AddAsync(field, Ct);
    }

    private static DisplayDraft Draft(string aspect = "16:9") => JsonSerializer.Deserialize<DisplayDraft>($$"""
        {
          "title": { "en": "Card", "ar": "بطاقة" },
          "trees": {
            "default": { "kind": "value", "id": "d1", "property": "image", "as": "image", "options": { "aspect": "{{aspect}}" } },
            "mobile": { "kind": "stack", "id": "m1", "tokens": { "spacing": "sm" }, "children": [
              { "kind": "value", "id": "m2", "property": "caption", "as": "text" },
              { "kind": "value", "id": "m3", "property": "image", "as": "image" } ] },
            "tablet": { "kind": "value", "id": "t1", "property": "image", "as": "image" },
            "desktop": { "kind": "value", "id": "k1", "property": "caption", "as": "text" },
            "amp": { "kind": "value", "id": "a1", "property": "image", "as": "image" }
          }
        }
        """, DisplayJson.Options)!;

    private static IAccessScopes Access()
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("u1");
        access.HasPermissionAsync(default!, default).ReturnsForAnyArgs(Task.FromResult(true));
        return access;
    }

    private async Task<T> InAsync<T>(string tenant, Func<DynamicFieldsDbContext, Task<T>> work)
    {
        await using var context = _database.For(tenant);
        return await work(context);
    }

    private Task<DisplayExport> ExportAsync(string tenant, params DisplayRef[] items) => InAsync(tenant, async context =>
        (await new ExportDisplaysHandler(new EfRepository<FieldDefinition>(context), new EfRepository<FieldDisplay>(context), Access())
            .Handle(new ExportDisplaysQuery(items), Ct)).Value);

    private Task<Ardalis.Result.Result<DisplayImportResult>> ImportAsync(string tenant, ImportDisplaysCommand command) => InAsync(tenant, async context =>
    {
        var info = new TenantInfo(tenant, tenant, TenantStatus.Active, [], "", "");
        var current = Substitute.For<ITenantContext>();
        current.TenantId.Returns(info.Id);
        var events = new DisplayEvents(new IntegrationEvents<DynamicFieldsDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<DynamicFieldsDbContext>(new IntegrationEventsOptions { Source = "dynamicfields" })));
        return await new ImportDisplaysHandler(new EfRepository<FieldDefinition>(context), new EfRepository<FieldDisplay>(context), Access(),
            TimeProvider.System, events, new DisplayCache(10, TimeSpan.FromMinutes(1), TimeProvider.System), current).Handle(command, Ct);
    });

    private Task SaveAsync(string tenant, string key, DisplayDraft draft, bool publish) => InAsync(tenant, async context =>
    {
        var versions = (await new EfRepository<FieldDefinition>(context).ListAsync(
            new Core.FieldAggregate.Specifications.FieldsByKeysSpec(["block.image"]), Ct))[0].Versions.Select(v => v.Snapshot).ToList();
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", key, draft, versions), "u1", Now);
        if (publish) display.Publish(DisplayRules.Check("block.image", key, display.Draft, versions, publishing: true), "u1", Now);
        await new EfRepository<FieldDisplay>(context).AddAsync(display, Ct);
        return true;
    });

    [Fact]
    public async Task ADisplayExportedAndImportedIntoACleanTenantKeepsEveryDeviceTree()
    {
        await SeedImageAsync("acme");
        await SeedImageAsync("globex");
        await SaveAsync("acme", "card", Draft(), publish: true);
        var export = await ExportAsync("acme", new DisplayRef("block.image", "card"), new DisplayRef("block.image", "nope"));
        export.Missing.ShouldHaveSingleItem().Reason.ShouldBe(DisplayExportReasons.NotFound);

        // Through JSON, as a file would carry it.
        var bundle = JsonSerializer.Deserialize<DisplayBundle>(JsonSerializer.Serialize(export.Bundle, DisplayJson.Options), DisplayJson.Options)!;

        var plan = (await ImportAsync("globex", new ImportDisplaysCommand(bundle, DryRun: true))).Value;
        plan.Applied.ShouldBeFalse();
        plan.Items.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            i => i.Action.ShouldBe(DisplayImportActions.Create), i => i.Publish.ShouldBeTrue(), i => i.Version.ShouldBe(-1));
        (await ExportAsync("globex", new DisplayRef("block.image", "card"))).Bundle.Displays.ShouldBeEmpty(); // a dry run saves nothing

        var done = await ImportAsync("globex", new ImportDisplaysCommand(bundle, Expected: [new("block.image", "card", -1)]));
        done.IsSuccess.ShouldBeTrue(string.Join("; ", done.Errors));
        done.Value.Applied.ShouldBeTrue();

        var again = (await ExportAsync("globex", new DisplayRef("block.image", "card"))).Bundle.Displays.ShouldHaveSingleItem();
        again.Revision.ShouldBe(1);
        JsonSerializer.Serialize(again.Trees, DisplayJson.Options).ShouldBe(JsonSerializer.Serialize(bundle.Displays[0].Trees, DisplayJson.Options));
        again.Title["ar"].ShouldBe("بطاقة");
        (await ImportAsync("globex", new ImportDisplaysCommand(bundle, DryRun: true))).Value.Items[0].Action.ShouldBe(DisplayImportActions.Same);
        (await InAsync("globex", c => c.Set<OutboxMessage>().CountAsync(Ct))).ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ACollisionIsKeptUnlessReplacedAndThenOnlyTheDraftChanges()
    {
        await SeedImageAsync("acme");
        await SeedImageAsync("globex");
        await SaveAsync("acme", "card", Draft(), publish: true);
        await SaveAsync("globex", "card", Draft("1:1"), publish: true);
        var bundle = (await ExportAsync("acme", new DisplayRef("block.image", "card"))).Bundle;

        var plan = (await ImportAsync("globex", new ImportDisplaysCommand(bundle, DryRun: true))).Value.Items.ShouldHaveSingleItem();
        plan.Action.ShouldBe(DisplayImportActions.Keep);
        plan.Collision.ShouldBeTrue();

        var kept = (await ImportAsync("globex", new ImportDisplaysCommand(bundle))).Value.Items[0];
        kept.Action.ShouldBe(DisplayImportActions.Keep);

        var replaced = (await ImportAsync("globex", new ImportDisplaysCommand(bundle, Replace: [new("block.image", "card")]))).Value.Items[0];
        replaced.Action.ShouldBe(DisplayImportActions.Replace);
        await using var context = _database.For("globex");
        var display = (await new EfRepository<FieldDisplay>(context).ListAsync(
            new Core.DisplayAggregate.Specifications.DisplaysOfFieldSpec("block.image"), Ct)).ShouldHaveSingleItem();
        display.HasDraftChanges.ShouldBeTrue();
        display.LatestRevision.ShouldBe(1); // readers still see what they saw
        display.Draft.Trees.Default.Options!.Value.GetProperty("aspect").GetString().ShouldBe("16:9");
        display.Published!.Snapshot.Trees.Default.Options!.Value.GetProperty("aspect").GetString().ShouldBe("1:1");
    }

    [Fact]
    public async Task AChangeSinceThePreviewRefusesTheWholeImportAndAMissingFieldIsLeftOut()
    {
        await SeedImageAsync("acme");
        await SeedImageAsync("globex");
        await SaveAsync("acme", "card", Draft(), publish: true);
        await SaveAsync("acme", "teaser", Draft(), publish: true);
        var bundle = (await ExportAsync("acme", new DisplayRef("block.image", "card"), new DisplayRef("block.image", "teaser"))).Bundle;
        var video = bundle.Displays[0] with { Field = "block.video" };
        bundle = DisplayBundle.Of([.. bundle.Displays, video]);

        var stale = await ImportAsync("globex", new ImportDisplaysCommand(bundle,
            Expected: [new("block.image", "card", -1), new("block.image", "teaser", 4)]));
        stale.Status.ShouldBe(Ardalis.Result.ResultStatus.Conflict);
        (await ExportAsync("globex", new DisplayRef("block.image", "card"))).Bundle.Displays.ShouldBeEmpty();

        var done = (await ImportAsync("globex", new ImportDisplaysCommand(bundle))).Value;
        done.Items.Count(i => i.Action == DisplayImportActions.Create).ShouldBe(2);
        done.Items.Single(i => i.Field == "block.video").Action.ShouldBe(DisplayImportActions.Blocked);

        var newer = await ImportAsync("globex", new ImportDisplaysCommand(bundle with { FormatVersion = 2 }));
        newer.Status.ShouldBe(Ardalis.Result.ResultStatus.Invalid);
    }
}
