using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Packs;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>Fields and displays as a configuration pack, through the real repositories: exported from one tenant, installed into others.</summary>
public sealed class PackStore : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static IAccessScopes Access(params string[] permissions)
    {
        var access = Substitute.For<IAccessScopes>();
        access.UserId.Returns("u1");
        access.HasPermissionAsync(default!, default)
            .ReturnsForAnyArgs(call => Task.FromResult(permissions.Length == 0 || permissions.Contains(call.Arg<string>())));
        return access;
    }

    private async Task<T> WithAsync<T>(string tenant, Func<FieldPackContributor, Task<T>> work, IAccessScopes? access = null)
    {
        await using var context = _database.For(tenant);
        var current = Substitute.For<ITenantContext>();
        current.TenantId.Returns(tenant);
        var events = new DisplayEvents(new IntegrationEvents<DynamicFieldsDbContext>(context, new IntegrationEventContext(),
            new IntegrationEventsSettings<DynamicFieldsDbContext>(new IntegrationEventsOptions { Source = "dynamicfields" })));
        var lookups = Substitute.For<ILookupClient>();
        lookups.CatalogAsync(default).ReturnsForAnyArgs(Task.FromResult<IReadOnlyList<LookupDescriptor>>([]));
        return await work(new FieldPackContributor(new EfRepository<FieldDefinition>(context), new EfRepository<FieldDefinition>(context),
            new EfRepository<FieldDisplay>(context), new EfRepository<FieldDisplay>(context), access ?? Access(), TimeProvider.System, events,
            new DisplayCache(10, TimeSpan.FromMinutes(1), TimeProvider.System), current, lookups, Options.Create(new DynamicFieldsOptions()),
            new PackTransaction(context)));
    }

    /// <summary>The whole starter library in <c>acme</c>, with a published display of the image block.</summary>
    private async Task SeedSourceAsync()
    {
        await using var context = _database.For("acme");
        var fields = new EfRepository<FieldDefinition>(context);
        var installed = await new InstallStarterFieldsHandler(fields, Access(), TimeProvider.System).Handle(new InstallStarterFieldsCommand(null), Ct);
        installed.IsSuccess.ShouldBeTrue(string.Join("; ", installed.Errors));

        var versions = (await fields.ListAsync(new FieldsByKeysSpec(["block.image"]), Ct))[0].Versions.Select(v => v.Snapshot).ToList();
        var draft = JsonSerializer.Deserialize<DisplayDraft>("""
            { "title": { "en": "Card", "ar": "بطاقة" },
              "trees": { "default": { "kind": "value", "id": "d1", "property": "image", "as": "image" } } }
            """, DisplayJson.Options)!;
        var display = FieldDisplay.Create(DisplayRules.Check("block.image", "card", draft, versions), "u1", Now);
        display.Publish(DisplayRules.Check("block.image", "card", display.Draft, versions, publishing: true), "u1", Now);
        await new EfRepository<FieldDisplay>(context).AddAsync(display, Ct);
    }

    private async Task<JsonElement> ExportAsync()
    {
        var exported = await WithAsync("acme", p => p.ExportAsync(new([
            new("dynamicfields.field", "post.news"), new("dynamicfields.display", "block.image/card")]), Ct));
        exported.Warnings.ShouldBeEmpty();
        // Through text, as a file would carry it.
        return JsonSerializer.Deserialize<JsonElement>(exported.Content.ShouldNotBeNull().GetRawText());
    }

    private static PackPartRequest Request(JsonElement content, bool system = true, params string[] replace) =>
        new(content, [new("dynamicfields.field", "post.news")], [], replace, system);

    private async Task<(int Fields, int Displays)> CountAsync(string tenant)
    {
        await using var context = _database.For(tenant);
        return (await context.Fields.CountAsync(Ct), await context.Displays.CountAsync(Ct));
    }

    private static string Report(IEnumerable<PackItem> items) =>
        string.Join("; ", items.Select(i => $"{i.Key}={i.Action} {i.Detail}"));

    [Fact]
    public async Task ACleanTenantGetsTheFieldsWithTheirChildrenAndASecondInstallChangesNothing()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();

        var plan = await WithAsync("globex", p => p.PlanAsync(Request(content), Ct));
        plan.Items.ShouldAllBe(i => i.Action == PackActions.Create && !i.Blocks, Report(plan.Items));
        plan.Items.Select(i => i.Key).ShouldContain("block.section"); // a child, which holds itself
        (await CountAsync("globex")).ShouldBe((0, 0)); // a plan saves nothing

        var done = await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));
        done.Items.ShouldAllBe(i => i.Action == PackActions.Create && !i.Blocks, Report(done.Items));
        done.Undo.ShouldNotBeNull();
        var post = done.Provides.Single(r => r.Type == "dynamicfields.field" && r.Key == "post.news").Facts!.Value;
        post.GetProperty("version").GetInt32().ShouldBe(1);
        post.GetProperty("root").GetBoolean().ShouldBeTrue();
        (await CountAsync("globex")).ShouldBe((plan.Items.Count - 1, 1));

        var again = await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));
        again.Items.ShouldAllBe(i => i.Action == PackActions.Skip, Report(again.Items));
        again.Undo.ShouldBeNull();
    }

    [Fact]
    public async Task AKindsSearchAndSharingDefaultsTravelWithThePack()
    {
        await SeedSourceAsync();
        var defaults = new SeoDefaults("{headline} | {site}", "{summary}", "{headline} – {section}", "Read: {summary}", "file-og-1");
        await using (var context = _database.For("acme"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var all = await fields.ListAsync(Ct);
            var news = all.Single(f => f.Key == "post.news");
            news.EditDraft(news.Draft with { SeoDefaults = defaults }, Now);
            news.Publish(all.Where(f => f.LatestVersion > 0).ToDictionary(f => f.Key, f => f.LatestVersion), "u1", Now);
            await fields.UpdateAsync(news, Ct);
        }

        var content = await ExportAsync();
        content.GetRawText().ShouldContain("{headline} | {site}");

        var done = await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));
        done.Items.ShouldAllBe(i => !i.Blocks, Report(done.Items));
        await using (var context = _database.For("globex"))
        {
            var installed = (await new EfRepository<FieldDefinition>(context).ListAsync(new FieldsByKeysSpec(["post.news"]), Ct)).Single();
            installed.Draft.SeoDefaults.ShouldBe(defaults);
            installed.GetVersion(installed.LatestVersion)!.Snapshot.SeoDefaults.ShouldBe(defaults);
        }

        // The same defaults again: nothing to do.
        (await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct))).Items.ShouldAllBe(i => i.Action == PackActions.Skip);
    }

    [Fact]
    public async Task UndoTakesBackWhatTheApplyMade()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();
        var done = await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));

        await WithAsync("globex", async p => { await p.UndoAsync(new(done.Undo!.Value, true), Ct); return true; });

        (await CountAsync("globex")).ShouldBe((0, 0));
    }

    [Fact]
    public async Task ADifferentFieldIsKeptUnlessReplacedAndThenOnlyItsDraftChanges()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();
        await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));
        await using (var context = _database.For("globex"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var quote = (await fields.FirstOrDefaultAsync(new FieldByKeySpec("block.quote"), Ct))!;
            quote.EditDraft(quote.Draft with { Title = "Our quote" }, Now);
            quote.Publish(new Dictionary<string, int>(), "u1", Now);
            await fields.UpdateAsync(quote, Ct);
        }

        var plan = await WithAsync("globex", p => p.PlanAsync(Request(content), Ct));
        var conflict = plan.Items.Single(i => i.Key == "block.quote");
        conflict.Action.ShouldBe(PackActions.Conflict);
        conflict.Replaceable.ShouldBeTrue();
        conflict.Blocks.ShouldBeFalse();

        var done = await WithAsync("globex", p => p.ApplyAsync(Request(content, true, conflict.Id), Ct));
        done.Items.Single(i => i.Key == "block.quote").Action.ShouldBe(PackActions.Update);

        await using var after = _database.For("globex");
        var saved = (await new EfRepository<FieldDefinition>(after).FirstOrDefaultAsync(new FieldDetailSpec("block.quote"), Ct))!;
        saved.Draft.Title.ShouldBe("Quote");
        saved.LatestVersion.ShouldBe(2);
        saved.GetVersion(2)!.Snapshot.Title.ShouldBe("Our quote"); // readers still see what they saw
    }

    /// <summary>
    /// Proposal #22: a field version's migration spec travels with the pack. A tenant that has the field's earlier version
    /// gets it in the draft, starting from its own newest version; publishing keeps it with the new version, and that
    /// tenant's export carries the same spec. A tenant without the field gets the field without it (nothing to migrate).
    /// </summary>
    [Fact]
    public async Task AFieldVersionsMigrationSpecRoundTripsThroughAPack()
    {
        await SeedSourceAsync();
        var before = await ExportAsync();
        await WithAsync("globex", p => p.ApplyAsync(Request(before), Ct));

        var spec = new FieldMigrationSpec(1, [
            new MigrationOp(MigrationOps.Rename, From: "saidBy", To: "author"),
            new MigrationOp(MigrationOps.SetDefault, To: "lang", Value: JsonDocument.Parse("\"ar\"").RootElement.Clone()),
            new MigrationOp(MigrationOps.Rename, From: "align", To: "alignment", Scope: MigrationScopes.Style)]);
        await using (var context = _database.For("acme"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var quote = (await fields.FirstOrDefaultAsync(new FieldByKeySpec("block.quote"), Ct))!;
            quote.EditDraft(Renamed(quote.Draft) with { Migration = spec }, Now);
            quote.Publish(new Dictionary<string, int>(), "u1", Now);
            await fields.UpdateAsync(quote, Ct);
        }

        var after = await ExportAsync();
        var packed = MigrationOf(after, "block.quote");
        packed.ShouldBe(Json(spec));

        var plan = await WithAsync("globex", p => p.PlanAsync(Request(after), Ct));
        var conflict = plan.Items.Single(i => i.Key == "block.quote");
        conflict.Action.ShouldBe(PackActions.Conflict);
        (await WithAsync("globex", p => p.ApplyAsync(Request(after, true, conflict.Id), Ct)))
            .Items.Single(i => i.Key == "block.quote").Action.ShouldBe(PackActions.Update);

        await using (var context = _database.For("globex"))
        {
            var fields = new EfRepository<FieldDefinition>(context);
            var quote = (await fields.FirstOrDefaultAsync(new FieldByKeySpec("block.quote"), Ct))!;
            quote.LatestVersion.ShouldBe(1);
            Json(quote.Draft.Migration).ShouldBe(Json(spec));
            quote.Publish(new Dictionary<string, int>(), "u1", Now).Snapshot.Migration.ShouldNotBeNull();
            await fields.UpdateAsync(quote, Ct);
        }
        var exported = await WithAsync("globex", p => p.ExportAsync(new([new("dynamicfields.field", "block.quote")]), Ct));
        MigrationOf(exported.Content!.Value, "block.quote").ShouldBe(Json(spec));

        // A tenant without the field: created and published as its version 1, with nothing to migrate from.
        (await WithAsync("initech", p => p.ApplyAsync(Request(after), Ct))).Items.ShouldAllBe(i => !i.Blocks, Report([]));
        await using var fresh = _database.For("initech");
        var created = (await new EfRepository<FieldDefinition>(fresh).FirstOrDefaultAsync(new FieldDetailSpec("block.quote"), Ct))!;
        created.LatestVersion.ShouldBe(1);
        created.GetVersion(1)!.Snapshot.Migration.ShouldBeNull();
        created.GetVersion(1)!.Snapshot.Properties.Select(p => p.Key).ShouldContain("author");
    }

    private static FieldDraft Renamed(FieldDraft quote) => quote with
    {
        Properties = [.. quote.Properties.Select(p => p.Key == "saidBy" ? p with { Key = "author" } : p),
            new FieldProperty("lang", "Language", PropertyKind.Choice, Required: true, Options: ["ar", "en"])],
        Style = [.. quote.Style.Select(s => s.Key == "align" ? s with { Key = "alignment" } : s)]
    };

    private static string Json(FieldMigrationSpec? spec) => JsonSerializer.Serialize(spec, FieldJson.Options);

    private static string MigrationOf(JsonElement pack, string key) =>
        pack.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("key").GetString() == key)
            .GetProperty("draft").GetProperty("migration").GetRawText();

    /// <summary>
    /// Proposal #20: the factbox and the correction travel with a post kind's pack (they are children of its body and
    /// sections) and arrive as they left: their schema types, values, choice options and style.
    /// </summary>
    [Fact]
    public async Task TheFactboxAndTheCorrectionRoundTripThroughAPack()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();
        var packed = content.GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("key").GetString()).ToList();
        packed.ShouldContain(StarterFields.Factbox);
        packed.ShouldContain(StarterFields.Correction);

        (await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct))).Items.ShouldAllBe(i => !i.Blocks, Report([]));

        await using var target = _database.For("globex");
        foreach (var key in (string[])[StarterFields.Factbox, StarterFields.Correction])
        {
            var field = (await new EfRepository<FieldDefinition>(target).FirstOrDefaultAsync(new FieldDetailSpec(key), Ct)).ShouldNotBeNull();
            field.LatestVersion.ShouldBe(1);
            var expected = FieldRules.Check(key, StarterFields.Find(key)!.Draft);
            JsonSerializer.Serialize(field.GetVersion(1)!.Snapshot.Properties, FieldJson.Options)
                .ShouldBe(JsonSerializer.Serialize(expected.Properties, FieldJson.Options));
            JsonSerializer.Serialize(field.GetVersion(1)!.Snapshot.Style, FieldJson.Options)
                .ShouldBe(JsonSerializer.Serialize(expected.Style, FieldJson.Options));
            field.GetVersion(1)!.Snapshot.SchemaType.ShouldBe(expected.SchemaType);
        }
        var body = (await new EfRepository<FieldDefinition>(target).FirstOrDefaultAsync(new FieldDetailSpec(StarterFields.Body), Ct))!;
        body.GetVersion(1)!.Snapshot.Children.Select(c => c.FieldKey).ShouldContain(StarterFields.Correction);
    }

    [Fact]
    public async Task ATakenUrlPrefixBlocksAndNothingIsSaved()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();
        var prefix = content.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "post.news")
            .GetProperty("draft").GetProperty("urlPrefix").GetString()!;
        await using (var context = _database.For("globex"))
        {
            var own = FieldDefinition.Create("post.own", new FieldDraft("Own", "Article", true, [], [], [], UrlPrefix: prefix), "u1", Now);
            own.Publish(new Dictionary<string, int>(), "u1", Now);
            await new EfRepository<FieldDefinition>(context).AddAsync(own, Ct);
        }

        var done = await WithAsync("globex", p => p.ApplyAsync(Request(content), Ct));

        var blocked = done.Items.Single(i => i.Key == "post.news");
        blocked.Blocks.ShouldBeTrue();
        blocked.Detail.ShouldNotBeNull().ShouldContain(prefix);
        done.Undo.ShouldBeNull();
        (await CountAsync("globex")).ShouldBe((1, 0));
    }

    [Fact]
    public async Task AUserWithoutTheRightIsRefusedAndAnUnreadablePartIsReportedInArabic()
    {
        await SeedSourceAsync();
        var content = await ExportAsync();

        var refused = await WithAsync("globex", p => p.ApplyAsync(Request(content, system: false), Ct),
            Access(DynamicFieldsPermissions.Read));
        refused.Items.ShouldContain(i => i.Blocks);
        (await CountAsync("globex")).ShouldBe((0, 0));

        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo("ar");
            var wrong = await WithAsync("globex", p => p.PlanAsync(Request(JsonSerializer.SerializeToElement(new { format = "other" })), Ct));
            wrong.Items.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
                i => i.Blocks.ShouldBeTrue(), i => i.Detail!.ShouldStartWith("هذا ليس ملف"));
        }
        finally { CultureInfo.CurrentUICulture = culture; }
    }

    [Fact]
    public async Task APartOfOnlyNeededResourcesReportsWhatTheTenantHas()
    {
        await SeedSourceAsync();

        var plan = await WithAsync("acme", p => p.PlanAsync(new(JsonSerializer.SerializeToElement(new { }),
            [new("dynamicfields.field", "post.news"), new("dynamicfields.field", "post.gone"), new("dynamicfields.display", "block.image/card")],
            [], [], true), Ct));

        plan.Items.ShouldBeEmpty();
        plan.Provides.Select(p => p.Key).ShouldBe(["post.news", "block.image/card"]);
    }
}
