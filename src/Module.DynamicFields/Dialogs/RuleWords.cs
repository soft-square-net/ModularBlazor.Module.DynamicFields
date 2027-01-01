using Microsoft.Extensions.Localization;
using Engine = soft.square.net.DynamicFields.Rendering.Logic;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// A value's rules in words, in the user's language: what the editor says under a value it has locked, the questions a
/// condition can ask and the comparisons a value can have in the field builder, and the builder's summary of a value's
/// rules. The sentences are keys of <c>i18n/ar.json</c>.
/// </summary>
public static class RuleWords
{
    /// <summary>A condition as a phrase: "Format is online", "Paid is Yes and Price is more than 0".</summary>
    public static string Condition(Engine.ValueCondition condition, IReadOnlyList<Engine.LogicValue> values, IStringLocalizer l)
    {
        var tests = condition.Tests ?? [];
        if (tests.Count == 0) return "…";
        var joiner = condition.Match == Engine.ConditionMatch.Any ? l["or"].Value : l["and"].Value;
        return string.Join($" {joiner} ", tests.Select(t => Test(t, values, l)));
    }

    /// <summary>One test as a phrase: "Seats is 10 or more".</summary>
    public static string Test(Engine.ValueTest test, IReadOnlyList<Engine.LogicValue> values, IStringLocalizer l)
    {
        if (string.IsNullOrWhiteSpace(test.Key)) return "…";
        var subject = values.FirstOrDefault(v => v.Key == test.Key);
        var operands = (test.To ?? []).Select(o => Operand(subject, o, l)).ToList();
        var to = operands.Count > 0 ? string.Join($" {l["or"].Value} ", operands) : "…";
        return l[Sentence(test.Op, subject?.Kind), Name(subject, test.Key, l), to];
    }

    /// <summary>A value's name: its label in the user's language, else its key.</summary>
    public static string Name(Engine.LogicValue? value, string key, IStringLocalizer l) =>
        value is null || string.IsNullOrWhiteSpace(value.Label) ? key : l[value.Label].Value;

    /// <summary>The sentence of a test, with {0} for the value's label and {1} for what it is compared with.</summary>
    public static string Sentence(Engine.TestOperator op, string? kind)
    {
        var date = IsDate(kind);
        return op switch
        {
            Engine.TestOperator.IsSet => "{0} is filled in",
            Engine.TestOperator.IsEmpty => "{0} is empty",
            Engine.TestOperator.Is => "{0} is {1}",
            Engine.TestOperator.IsNot => "{0} is not {1}",
            Engine.TestOperator.GreaterThan => date ? "{0} is after {1}" : "{0} is more than {1}",
            Engine.TestOperator.AtLeast => date ? "{0} is on or after {1}" : "{0} is {1} or more",
            Engine.TestOperator.LessThan => date ? "{0} is before {1}" : "{0} is less than {1}",
            Engine.TestOperator.AtMost => date ? "{0} is on or before {1}" : "{0} is {1} or less",
            _ => "{0} contains {1}"
        };
    }

    /// <summary>The question of a test as the builder offers it, between the value and what it is compared with.</summary>
    public static string Question(Engine.TestOperator op, string kind)
    {
        var date = IsDate(kind);
        return op switch
        {
            Engine.TestOperator.IsSet => "is filled in",
            Engine.TestOperator.IsEmpty => "is empty",
            Engine.TestOperator.Is => "is",
            Engine.TestOperator.IsNot => "is not",
            Engine.TestOperator.GreaterThan => date ? "is after" : "is more than",
            Engine.TestOperator.AtLeast => date ? "is on or after" : "is at least",
            Engine.TestOperator.LessThan => date ? "is before" : "is less than",
            Engine.TestOperator.AtMost => date ? "is on or before" : "is at most",
            _ => "contains"
        };
    }

    /// <summary>How a value must compare with another, as the builder offers it.</summary>
    public static string Comparison(Engine.ComparisonOperator op, string kind)
    {
        var date = IsDate(kind);
        return op switch
        {
            Engine.ComparisonOperator.GreaterThan => date ? "must be after" : "must be more than",
            Engine.ComparisonOperator.AtLeast => date ? "must be on or after" : "must be at least",
            Engine.ComparisonOperator.LessThan => date ? "must be before" : "must be less than",
            Engine.ComparisonOperator.AtMost => date ? "must be on or before" : "must be at most",
            Engine.ComparisonOperator.Same => "must be the same as",
            _ => "must be different from"
        };
    }

    /// <summary>A value's rules as short phrases, for the builder's list of values: "Shows when Paid is Yes".</summary>
    public static IReadOnlyList<string> Summary(Engine.LogicValue value, IReadOnlyList<Engine.LogicValue> values, IStringLocalizer l)
    {
        var words = new List<string>();
        if (value.Rules is not { } rules) return words;
        if (rules.Formula is { } formula) words.Add(l["Calculated: {0}", formula]);
        if (rules.VisibleWhen is { } shows) words.Add(l["Shows when {0}", Condition(shows, values, l)]);
        if (rules.EnabledWhen is { } opens) words.Add(l["Can be changed when {0}", Condition(opens, values, l)]);
        if (rules.RequiredWhen is { } needed) words.Add(l["Required when {0}", Condition(needed, values, l)]);
        if (rules.Pattern is not null) words.Add(l["Checks the format"]);
        if (rules is { MinItems: { } min, MaxItems: { } max }) words.Add(l["{0} to {1} values", min, max]);
        else if (rules.MinItems is { } fewest) words.Add(l["At least {0} values", fewest]);
        else if (rules.MaxItems is { } most) words.Add(l["At most {0} values", most]);
        if (rules.Earliest is { } first) words.Add(l["On or after {0}", first]);
        if (rules.Latest is { } last) words.Add(l["On or before {0}", last]);
        foreach (var comparison in rules.Compare ?? [])
            words.Add($"{l[Comparison(comparison.Op, value.Kind)].Value} {Name(values.FirstOrDefault(v => v.Key == comparison.Other), comparison.Other, l)}");
        return words;
    }

    private static bool IsDate(string? kind) => kind is "Date" or "DateTime";

    private static string Operand(Engine.LogicValue? subject, string operand, IStringLocalizer l) => subject?.Kind switch
    {
        "Boolean" => operand == "true" ? l["Yes"].Value : l["No"].Value,
        "Choice" => l[$"option: {operand}"] is { ResourceNotFound: false } text ? text.Value : operand,
        _ => operand
    };
}
