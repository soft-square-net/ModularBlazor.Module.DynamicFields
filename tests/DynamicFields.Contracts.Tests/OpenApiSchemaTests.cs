using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using soft.square.net.DynamicFields.Contracts;

namespace soft.square.net.DynamicFields.Contracts.Tests;

/// <summary>
/// Compares each wire type of the package with its schema in the committed OpenAPI document: the same JSON property
/// names (as System.Text.Json's web defaults serialize them, which is what the server and the consumers use), the same
/// JSON types and nullability, and the same required properties.
/// </summary>
public sealed class OpenApiSchemaTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver() };

    private static readonly JsonObject Schemas = LoadSchemas();

    private static JsonObject LoadSchemas()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "openapi", "dynamicfields.json");
        var document = JsonNode.Parse(File.ReadAllText(path))!;
        return document["components"]!["schemas"]!.AsObject();
    }

    /// <summary>Every record of the package that travels on the wire (Device is not: it is only a parameter of DisplayTrees' helpers).</summary>
    public static TheoryData<string> WireTypes()
    {
        var data = new TheoryData<string>();
        foreach (var type in typeof(ContentReport).Assembly.GetExportedTypes()
                     .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetMethod("<Clone>$") is not null)
                     .OrderBy(t => t.Name))
            data.Add(type.Name);
        return data;
    }

    private static Type TypeNamed(string name) => typeof(ContentReport).Assembly.GetExportedTypes().Single(t => t.Name == name);

    [Fact]
    public void The_package_has_the_validate_jsonld_and_display_types()
    {
        var names = WireTypes().Select(row => row.Data).ToHashSet();
        string[] expected = [
            "ContentNode", "ContentTree", "NodeValues", "ContentReport", "ContentIssue", "PartialNode", "PartialTree", "PartialContentReport", "JsonLdAsset", "JsonLdReference", "JsonLdReport",
            "DisplayTrees", "DisplayNode", "DisplayCondition", "DisplayDraft", "DisplayIssue", "DisplayRevisionInfo",
            "DisplaySummaryDto", "DisplayDetailDto", "DisplayCheckDto"];
        expected.Where(n => !names.Contains(n)).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(WireTypes))]
    public void Serializes_with_the_properties_of_its_OpenAPI_schema(string name)
    {
        var schema = Schemas[name]?.AsObject();
        schema.ShouldNotBeNull($"src/openapi/dynamicfields.json has no schema '{name}'");

        var info = Web.GetTypeInfo(TypeNamed(name));
        var schemaProperties = schema["properties"]!.AsObject();

        info.Properties.Select(p => p.Name).Order().ShouldBe(schemaProperties.Select(p => p.Key).Order(),
            $"{name}: JSON property names");

        var nullability = new NullabilityInfoContext();
        foreach (var property in info.Properties)
        {
            var member = (PropertyInfo)property.AttributeProvider!;
            var expected = Describe(member.PropertyType, nullability.Create(member).ReadState == NullabilityState.Nullable);
            var actual = Describe(schemaProperties[property.Name]!);
            // A JsonElement? parameter defaulting to null (PartialNode's content and style) is exported as {}: any JSON
            // value, null included; elsewhere as a nullable reference.
            if (expected == "ref:JsonElement?" && actual == "any") continue;
            actual.ShouldBe(expected, $"{name}.{property.Name}");
        }
    }

    [Theory]
    [MemberData(nameof(WireTypes))]
    public void Requires_what_its_OpenAPI_schema_requires(string name)
    {
        var type = TypeNamed(name);
        var constructor = type.GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
        var required = constructor.GetParameters().Where(p => !p.HasDefaultValue)
            .Select(p => JsonNamingPolicy.CamelCase.ConvertName(p.Name!)).Order().ToList();

        var schemaRequired = (Schemas[name]!["required"]?.AsArray() ?? []).Select(n => n!.GetValue<string>()).Order().ToList();
        schemaRequired.ShouldBe(required, $"{name}: required properties");
    }

    [Fact]
    public void A_report_serializes_as_the_validate_endpoints_answer()
    {
        var report = ContentReport.Of(
            [new ContentIssue("/children/0/content/title", "Required.", "required", new Dictionary<string, string> { ["property"] = "title" })],
            [new ContentIssue("/content/image", "The file was withdrawn.")]);

        var json = JsonSerializer.SerializeToNode(report, Web)!.AsObject();

        json["valid"]!.GetValue<bool>().ShouldBeFalse();
        json["issues"]![0]!.ToJsonString().ShouldBe("""{"path":"/children/0/content/title","message":"Required.","code":"required","args":{"property":"title"}}""");
        json["warnings"]![0]!.ToJsonString().ShouldBe("""{"path":"/content/image","message":"The file was withdrawn.","code":null,"args":null}""");
        JsonSerializer.Deserialize<ContentReport>(json.ToJsonString(), Web)!.Issues[0].Args!["property"].ShouldBe("title");
    }

    [Fact]
    public void An_issue_from_an_older_server_reads_without_code_and_args()
    {
        var issue = JsonSerializer.Deserialize<ContentIssue>("""{"path":"/content","message":"Invalid."}""", Web)!;
        issue.ShouldBe(new ContentIssue("/content", "Invalid."));
    }

    // ---- a small description of a JSON type, from the CLR side and from the schema side ----

    private static string Describe(Type type, bool nullable)
    {
        if (Nullable.GetUnderlyingType(type) is { } inner) return Describe(inner, true);
        var kind = type switch
        {
            _ when type == typeof(string) => "string",
            _ when type == typeof(int) || type == typeof(long) => "integer",
            _ when type == typeof(bool) => "boolean",
            _ when type == typeof(DateTimeOffset) => "string",
            _ when type == typeof(JsonElement) => "ref:JsonElement",
            _ when type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>) => "object",
            _ when type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>) => "array",
            _ => "ref:" + type.Name
        };
        return nullable ? kind + "?" : kind;
    }

    private static string Describe(JsonNode schema)
    {
        if (schema["$ref"] is { } reference) return "ref:" + reference.GetValue<string>().Split('/')[^1];
        if (schema["oneOf"] is JsonArray oneOf)
        {
            var nonNull = oneOf.Where(s => s!["type"]?.GetValue<string>() != "null").ToList();
            return nonNull.Count == 1 && nonNull.Count < oneOf.Count ? Describe(nonNull[0]!) + "?" : "oneOf";
        }
        return schema["type"] switch
        {
            JsonArray types => types.Select(t => t!.GetValue<string>()).Where(t => t != "null").Single() + (types.Count > 1 ? "?" : ""),
            JsonValue type => type.GetValue<string>(),
            _ => "any"
        };
    }
}
