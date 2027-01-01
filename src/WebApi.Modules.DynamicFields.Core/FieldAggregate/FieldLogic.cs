namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>A field's values as <see cref="ValueLogic"/> reads them.</summary>
public static class FieldLogic
{
    public static IReadOnlyList<LogicValue> ValuesOf(IEnumerable<FieldProperty> properties) =>
        [.. properties.Select(p => new LogicValue(p.Key, p.Label, p.Kind.ToString(), p.Multiple, p.Required, p.Rules, p.Options))];

    /// <summary>
    /// Whether a value shows or can be edited only while a condition holds. Such a value is not required by its kind's
    /// check or by the compiled schema, even when it says it is required: its rules ask for it while it shows and can be
    /// edited.
    /// </summary>
    public static bool IsConditional(FieldProperty property) =>
        property.Rules is { VisibleWhen: not null } or { EnabledWhen: not null };

    /// <summary>Whether a value is required whatever the other values are.</summary>
    public static bool IsAlwaysRequired(FieldProperty property) => property.Required && !IsConditional(property);
}
