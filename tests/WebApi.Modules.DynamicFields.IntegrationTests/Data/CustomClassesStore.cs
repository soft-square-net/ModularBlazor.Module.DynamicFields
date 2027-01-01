using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.IntegrationTests.Data;

/// <summary>Custom CSS classes through the real repository: in the draft and in the version it is published as.</summary>
public sealed class CustomClassesStore : IDisposable
{
    private readonly DynamicFieldsDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task ADraftAndItsVersionKeepTheirClasses()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);
        await using (var context = _database.For("acme"))
        {
            var field = FieldDefinition.Create("block.note", new FieldDraft("Note", "WebPageElement", false,
                [new FieldProperty("text", "Text", PropertyKind.Text, CustomClasses: "big  wide")], [], [], CustomClasses: ".lead"), "u1", now);
            field.Publish(new Dictionary<string, int>(), "u1", now);
            await new EfRepository<FieldDefinition>(context).AddAsync(field, ct);
        }

        await using var again = _database.For("acme");
        var stored = (await new EfRepository<FieldDefinition>(again).ListAsync(new FieldsByKeysSpec(["block.note"]), ct)).Single();
        stored.Draft.CustomClasses.ShouldBe("lead");
        var version = stored.Versions.Single().Snapshot;
        version.CustomClasses.ShouldBe("lead");
        version.Properties.Single().CustomClasses.ShouldBe("big wide");
    }
}
