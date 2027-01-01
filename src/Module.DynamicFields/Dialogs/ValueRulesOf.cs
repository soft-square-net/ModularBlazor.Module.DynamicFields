using System.Text.Json;
using System.Text.Json.Serialization;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The rules of a field's values as the shared engine reads them. The API client has its own classes for the same JSON;
/// the engine (formulas, conditions, checks) is DynamicFields.Rendering's, the one the renderer uses, so the form
/// calculates and hides exactly as the published page does.
/// </summary>
public static class ValueRulesOf
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    public static IReadOnlyList<LogicValue> Values(IEnumerable<FieldProperty> properties) =>
        [.. properties.Select(Value)];

    public static LogicValue Value(FieldProperty p) =>
        new(p.Key, p.Label, p.Kind.ToString(), p.Multiple == true, p.Required == true, Read(p.Rules), p.Options?.ToList());

    /// <summary>A value's rules in the engine's types; null when it has none.</summary>
    public static Engine.ValueRules? Read(WebApi.Modules.DynamicFields.Client.ValueRules? rules) =>
        rules is null ? null : JsonSerializer.Deserialize<Engine.ValueRules>(JsonSerializer.Serialize(rules, Json), Json);

    /// <summary>Rules in the API client's types; null when nothing is set.</summary>
    public static WebApi.Modules.DynamicFields.Client.ValueRules? Write(Engine.ValueRules? rules) =>
        rules is null || rules.IsEmpty() ? null
        : JsonSerializer.Deserialize<WebApi.Modules.DynamicFields.Client.ValueRules>(JsonSerializer.Serialize(rules, Json), Json);
}
