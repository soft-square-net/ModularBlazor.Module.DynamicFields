using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Messaging;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Data.Messaging;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>Displays through the real repository: draft, revisions and the published event, saved together.</summary>
public sealed class DisplayStore : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 9, 0, 0, TimeSpan.Zero);
    private readonly DynamicFieldsDatabase _database = new();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _database.Dispose();

    private static readonly FieldSnapshot Image = FieldDefinition.Create("block.image", StarterFields.Find("block.image")!.Draft, "u1", Now)
        .Publish(new Dictionary<string, int>(), "u1", Now).Snapshot;

    private static DisplayDraft Card() => JsonSerializer.Deserialize<DisplayDraft>("""
        {
          "title": { "en": "Card", "ar": "بطاقة" },
          "trees": {
            "default": { "kind": "stack", "children": [
              { "kind": "value", "property": "image", "as": "image" },
              { "kind": "value", "property": "caption", "as": "text", "if": { "has-value": "caption" } } ] },
            "mobile": { "kind": "value", "property": "image", "as": "image" }
          }
        }
        """, DisplayJson.Options)!;

    private static DisplayEvents Events(DynamicFieldsDbContext context) => new(new IntegrationEvents<DynamicFieldsDbContext>(context,
        new IntegrationEventContext(), new IntegrationEventsSettings<DynamicFieldsDbContext>(new IntegrationEventsOptions { Source = "dynamicfields" })));

    [Fact]
    public async Task APublishedDisplayIsStoredWithItsRevisionAndItsEvent()
    {
        await using (var context = _database.For("acme"))
            await new EfRepository<FieldDisplay>(context).AddAsync(
                FieldDisplay.Create(DisplayRules.Check("block.image", "card", Card(), [Image]), "u1", Now), Ct);

        await using (var context = _database.For("acme"))
        {
            var repository = new EfRepository<FieldDisplay>(context);
            var display = (await repository.FirstOrDefaultAsync(new DisplayByKeySpec("block.image", "card"), Ct))!;
            var revision = display.Publish(DisplayRules.Check("block.image", "card", display.Draft, [Image], publishing: true), "u1", Now);
            Events(context).Published(revision.Snapshot, Now);
            await repository.UpdateAsync(display, Ct);
        }

        await using (var context = _database.For("acme"))
        {
            var found = await new EfRepository<FieldDisplay>(context).ListAsync(new PublishedDisplaysOfFieldsSpec(["block.image"]), Ct);
            var display = found.ShouldHaveSingleItem();
            display.LatestRevision.ShouldBe(1);
            display.Published!.Snapshot.Trees.Mobile!.Property.ShouldBe("image");
            display.Published.Snapshot.Title["ar"].ShouldBe("بطاقة");
            display.Draft.Trees.Default.Nodes![1].If!.HasValue.ShouldBe("caption");

            var sent = (await context.Set<OutboxMessage>().ToListAsync(Ct)).Select(m => IntegrationEnvelope.Parse(m.Envelope)).ToList();
            var envelope = sent.ShouldHaveSingleItem();
            envelope.Type.ShouldBe(DisplayEvents.DisplayPublished);
            envelope.Subject.ShouldBe("field:block.image");
            envelope.DataAs<DisplayPublication>().ShouldSatisfyAllConditions(
                p => p.Display.ShouldBe("card"), p => p.Revision.ShouldBe(1), p => p.Fits.ShouldBe("^1"));
        }

        await using (var other = _database.For("globex"))
            (await new EfRepository<FieldDisplay>(other).ListAsync(new DisplaysOfFieldSpec("block.image"), Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task ADraftResolveReadsEveryDisplayOfTheFieldsPublishedOrNot()
    {
        await using (var context = _database.For("acme"))
        {
            var repository = new EfRepository<FieldDisplay>(context);
            var published = FieldDisplay.Create(DisplayRules.Check("block.image", "card", Card(), [Image]), "u1", Now);
            published.Publish(DisplayRules.Check("block.image", "card", published.Draft, [Image], publishing: true), "u1", Now);
            await repository.AddAsync(published, Ct);
            await repository.AddAsync(FieldDisplay.Create(DisplayRules.Check("block.image", "teaser", Card(), [Image]), "u1", Now), Ct);
        }

        await using (var context = _database.For("acme"))
        {
            var repository = new EfRepository<FieldDisplay>(context);
            (await repository.ListAsync(new PublishedDisplaysOfFieldsSpec(["block.image"]), Ct)).Select(d => d.Key).ShouldBe(["card"]);
            var all = await repository.ListAsync(new DisplaysOfFieldsSpec(["block.image", "block.video"]), Ct);
            all.Select(d => d.Key).ShouldBe(["card", "teaser"], ignoreOrder: true);
            all.Single(d => d.Key == "teaser").Draft.Trees.Default.ShouldNotBeNull();
        }

        await using (var other = _database.For("globex"))
            (await new EfRepository<FieldDisplay>(other).ListAsync(new DisplaysOfFieldsSpec(["block.image"]), Ct)).ShouldBeEmpty();
    }

    [Fact]
    public async Task AKeyIsUniqueWithinItsField()
    {
        await using var context = _database.For("acme");
        var repository = new EfRepository<FieldDisplay>(context);
        await repository.AddAsync(FieldDisplay.Create(DisplayRules.Check("block.image", "card", Card(), [Image]), "u1", Now), Ct);

        await Should.ThrowAsync<DbUpdateException>(() =>
            repository.AddAsync(FieldDisplay.Create(DisplayRules.Check("block.image", "card", Card(), [Image]), "u1", Now), Ct));
    }
}
