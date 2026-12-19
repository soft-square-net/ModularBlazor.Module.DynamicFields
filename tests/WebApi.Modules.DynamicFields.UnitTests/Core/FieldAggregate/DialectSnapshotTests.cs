using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.FieldAggregate;

/// <summary>Published versions record the dialect they compile to, so a later dialect never changes an old version.</summary>
public class DialectSnapshotTests
{
    [Fact]
    public void APublishedVersionRecordsTheDialect()
    {
        var version = FieldDefinition.Create("block.image", Image(), "author-1", Now).Publish(new Dictionary<string, int>(), "author-1", Now);

        version.Snapshot.Dialect.ShouldBe("https://schemas.soft-square.net/dynamicfields/2026-12/dialect");
        JsonNode.Parse(version.SnapshotJson)!["dialect"]!.GetValue<string>().ShouldBe(FieldDialect.Uri);
        FieldSchemaCompiler.Compile(version.Snapshot)["$schema"]!.GetValue<string>().ShouldBe(FieldDialect.Uri);
    }

    [Fact]
    public void AVersionStoredBeforeDialectsWereRecordedCompilesWithThe202612Dialect()
    {
        var stored = JsonNode.Parse(JsonSerializer.Serialize(Publish("block.image", Image(), new Dictionary<string, int>()), FieldJson.Options))!.AsObject();
        stored.Remove("dialect");
        var old = JsonSerializer.Deserialize<FieldSnapshot>(stored.ToJsonString(), FieldJson.Options)!;

        old.Dialect.ShouldBeNull();
        FieldDialect.Of(old).ShouldBe(FieldDialect.Uri);
        FieldSchemaCompiler.Compile(old)["$schema"]!.GetValue<string>().ShouldBe(FieldDialect.Uri);
    }

    [Fact]
    public void ADialectThisModuleDoesNotKnowIsAnError()
    {
        var future = Publish("block.image", Image(), new Dictionary<string, int>()) with
        {
            Dialect = "https://schemas.soft-square.net/dynamicfields/2027-06/dialect"
        };

        Should.Throw<InvalidOperationException>(() => FieldSchemaCompiler.Compile(future)).Message.ShouldContain("2027-06");
    }

    [Fact]
    public void TheIndexVocabularyIsPartOfTheDialect()
    {
        FieldDialect.Names.ShouldContain("index");
        FieldDialect.Vocabularies["index"].ShouldBeFalse(); // annotates only
        var dialect = JsonNode.Parse(FieldDialect.Read("dialect")!)!;
        dialect["$vocabulary"]![$"{FieldDialect.Base}/vocab/index"]!.GetValue<bool>().ShouldBeFalse();
        dialect["allOf"]!.AsArray().Select(a => a!["$ref"]!.GetValue<string>()).ShouldContain("meta/index");
        JsonNode.Parse(FieldDialect.Read("index")!)!["properties"]!.AsObject().Select(p => p.Key).ShouldBe(["x-index"]);
    }
}
