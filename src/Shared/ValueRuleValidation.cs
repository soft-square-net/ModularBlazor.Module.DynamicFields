// Shared, one source file for two assemblies (see ValueRules.cs): the server refuses a draft whose rules have one of
// these problems, and the field builder shows the same problems while the rules are written.
#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Logic;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>A problem with the rules of one value (<see cref="Key"/>), for the person writing them.</summary>
public sealed record RuleProblem(string Key, RuleText Problem);

/// <summary>Whether a field's value rules can work: each rule on its own, and the values' rules together.</summary>
public static partial class RuleValidation
{
    public const int MaxTests = 10;
    public const int MaxComparisons = 10;
    public const int MaxPatternLength = 500;
    public const int MaxMessageLength = 300;
    public const int MaxItemCount = 1000;
    public const int MaxOperands = 200;
    public const int MaxOperandLength = 500;
    public const int MaxExtensions = 30;
    public const int MaxPixels = 100_000;

    [GeneratedRegex(@"^(?:\.[a-z0-9]{1,16}){1,2}$")]
    private static partial Regex FileExtension();

    [GeneratedRegex("^[a-z]{2,3}(?:-[A-Za-z0-9]{2,8})*$")]
    private static partial Regex LanguageTag();

    /// <summary>What a kind is compared as: <c>number</c>, <c>date</c>, <c>text</c> or <c>boolean</c>; null: it is not compared.</summary>
    public static string? Family(string kind) => kind switch
    {
        "Integer" or "Decimal" => "number",
        "Date" or "DateTime" => "date",
        "Text" or "Url" or "Choice" => "text",
        "Boolean" => "boolean",
        _ => null
    };

    /// <summary>The tests a condition can make of a value of this kind, the likeliest first.</summary>
    public static IReadOnlyList<TestOperator> OperatorsFor(string kind, bool multiple)
    {
        if (multiple) return [TestOperator.IsSet, TestOperator.IsEmpty, TestOperator.Contains];
        return kind switch
        {
            "Text" or "Url" => [TestOperator.IsSet, TestOperator.IsEmpty, TestOperator.Is, TestOperator.IsNot, TestOperator.Contains],
            "RichText" => [TestOperator.IsSet, TestOperator.IsEmpty, TestOperator.Contains],
            "Integer" or "Decimal" or "Date" or "DateTime" =>
            [
                TestOperator.IsSet, TestOperator.IsEmpty, TestOperator.Is, TestOperator.IsNot,
                TestOperator.GreaterThan, TestOperator.AtLeast, TestOperator.LessThan, TestOperator.AtMost
            ],
            "Boolean" => [TestOperator.Is],
            "Choice" => [TestOperator.Is, TestOperator.IsNot, TestOperator.IsSet, TestOperator.IsEmpty],
            _ => [TestOperator.IsSet, TestOperator.IsEmpty, TestOperator.Is, TestOperator.IsNot]
        };
    }

    /// <summary>The comparisons with another value that a value of this kind can have; none for kinds that are not compared.</summary>
    public static IReadOnlyList<ComparisonOperator> ComparisonsFor(string kind) => Family(kind) switch
    {
        "number" or "date" =>
        [
            ComparisonOperator.GreaterThan, ComparisonOperator.AtLeast, ComparisonOperator.LessThan,
            ComparisonOperator.AtMost, ComparisonOperator.Same, ComparisonOperator.Different
        ],
        "text" or "boolean" => [ComparisonOperator.Same, ComparisonOperator.Different],
        _ => []
    };

    /// <summary>Whether two values of a field can be compared: both single, and compared as the same thing.</summary>
    public static bool Comparable(LogicValue value, LogicValue other) =>
        value.Key != other.Key && !value.Multiple && !other.Multiple && Family(value.Kind) is { } family && family == Family(other.Kind);

    /// <summary>The rules as they are kept: texts trimmed, empty messages and operands out, null when nothing is set.</summary>
    public static ValueRules? Normalize(ValueRules? rules)
    {
        if (rules is null) return null;
        static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        static IReadOnlyDictionary<string, string>? Words(IReadOnlyDictionary<string, string>? texts)
        {
            if (texts is null) return null;
            var kept = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (language, text) in texts)
                if (!string.IsNullOrWhiteSpace(text)) kept[language.Trim()] = text.Trim();
            return kept.Count > 0 ? kept : null;
        }
        static ValueCondition? Condition(ValueCondition? condition) => condition is null ? null : condition with
        {
            Tests = [.. (condition.Tests ?? []).Where(t => t is not null).Select(t => t with
            {
                Key = t.Key?.Trim() ?? "",
                To = t.Op is TestOperator.IsSet or TestOperator.IsEmpty ? null
                    : t.To is null ? null : [.. t.To.Select(o => o?.Trim() ?? "").Where(o => o.Length > 0)]
            })]
        };

        var compare = rules.Compare?.Where(c => c is not null)
            .Select(c => c with { Other = c.Other?.Trim() ?? "", Message = Words(c.Message) }).ToList();
        Dictionary<string, IReadOnlyDictionary<string, string>>? messages = null;
        foreach (var (rule, texts) in rules.Messages ?? new Dictionary<string, IReadOnlyDictionary<string, string>>())
            if (Words(texts) is { } kept) (messages ??= new(StringComparer.Ordinal))[rule] = kept;

        // ".JPG", "jpg" and "*.jpg" are all the extension .jpg.
        var extensions = rules.Extensions?.Where(e => !string.IsNullOrWhiteSpace(e))
            .Select(e => "." + e.Trim().TrimStart('*').TrimStart('.').ToLowerInvariant()).Distinct(StringComparer.Ordinal).ToList();

        var normalized = new ValueRules(Clean(rules.Formula), Condition(rules.VisibleWhen), Condition(rules.EnabledWhen), Condition(rules.RequiredWhen),
            string.IsNullOrWhiteSpace(rules.Pattern) ? null : rules.Pattern, rules.MinItems, rules.MaxItems, Clean(rules.Earliest), Clean(rules.Latest),
            compare is { Count: > 0 } ? compare : null, messages,
            extensions is { Count: > 0 } ? extensions : null, rules.MinSize, rules.MaxSize, rules.MinWidth, rules.MinHeight);
        return normalized.IsEmpty() ? null : normalized;
    }

    /// <summary>Every problem with a field's value rules, in the field's order; none when they can all work.</summary>
    public static IReadOnlyList<RuleProblem> Check(IReadOnlyList<LogicValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var problems = new List<RuleProblem>();
        var byKey = new Dictionary<string, LogicValue>(StringComparer.Ordinal);
        foreach (var value in values) byKey.TryAdd(value.Key, value);

        foreach (var value in values)
        {
            if (value.Rules is not { } rules) continue;
            var name = string.IsNullOrWhiteSpace(value.Label) ? value.Key : value.Label;
            void Add(string text, params object[] args) => problems.Add(new(value.Key, new RuleText(text, args)));
            string NameOf(LogicValue other) => string.IsNullOrWhiteSpace(other.Label) ? other.Key : other.Label;

            if (rules.Formula is { } text)
            {
                if (!ValueLogic.ComputableKinds.Contains(value.Kind)) Add("'{0}': only text, numbers, yes/no and dates can be calculated.", name);
                else if (value.Multiple) Add("'{0}': a calculated value holds one value, not a list.", name);
                if (value.Required) Add("'{0}': a calculated value is filled in by its formula, so it can't be required.", name);
                if (rules.EnabledWhen is not null || rules.RequiredWhen is not null)
                    Add("'{0}': a calculated value is never typed, so it can't have a rule for when it can be edited or is required.", name);
                if (!ValueFormula.TryParse(text, out var formula, out var error)) Add("The formula of '{0}' has a mistake: {1}", name, error!);
                else
                    foreach (var key in formula!.References)
                    {
                        if (key == value.Key) Add("The formula of '{0}' can't use '{0}' itself.", name);
                        else if (!byKey.ContainsKey(key)) Add("The formula of '{0}' uses '{1}', but the field has no value with that key.", name, key);
                    }
            }

            void Condition(ValueCondition? condition)
            {
                if (condition is null) return;
                var tests = condition.Tests ?? [];
                if (tests.Count == 0)
                {
                    Add("'{0}': add a condition to the rule, or remove the rule.", name);
                    return;
                }
                if (tests.Count > MaxTests)
                {
                    Add("'{0}': a rule has at most {1} conditions.", name, MaxTests);
                    return;
                }
                if (!Enum.IsDefined(condition.Match)) Add("'{0}': a rule needs all of its conditions or any of them.", name);
                foreach (var test in tests)
                {
                    if (string.IsNullOrWhiteSpace(test?.Key))
                    {
                        Add("'{0}': choose the value each condition looks at.", name);
                        continue;
                    }
                    if (test.Key == value.Key)
                    {
                        Add("'{0}' can't depend on itself.", name);
                        continue;
                    }
                    if (!byKey.TryGetValue(test.Key, out var subject))
                    {
                        Add("'{0}': a condition looks at '{1}', but the field has no value with that key.", name, test.Key);
                        continue;
                    }
                    var other = NameOf(subject);
                    if (!OperatorsFor(subject.Kind, subject.Multiple).Contains(test.Op))
                    {
                        Add("'{0}': '{1}' can't be tested that way.", name, other);
                        continue;
                    }
                    if (test.Op is TestOperator.IsSet or TestOperator.IsEmpty) continue;
                    var operands = (test.To ?? []).Where(o => !string.IsNullOrWhiteSpace(o)).ToList();
                    if (operands.Count == 0)
                    {
                        Add("'{0}': the condition on '{1}' needs something to compare with.", name, other);
                        continue;
                    }
                    if (operands.Count > MaxOperands || operands.Any(o => o.Length > MaxOperandLength))
                    {
                        Add("'{0}': the condition on '{1}' has too much to compare with.", name, other);
                        continue;
                    }
                    if (test.Op is TestOperator.GreaterThan or TestOperator.AtLeast or TestOperator.LessThan or TestOperator.AtMost && operands.Count != 1)
                    {
                        Add("'{0}': the condition on '{1}' compares with one value.", name, other);
                        continue;
                    }
                    foreach (var operand in operands)
                        switch (subject.Kind)
                        {
                            case "Integer" or "Decimal" when ValueLogic.Number(operand) is null:
                                Add("'{0}': '{1}' is not a number.", name, operand);
                                break;
                            case "Date" when ValueLogic.Date(operand) is null:
                            case "DateTime" when ValueLogic.Date(operand) is null && ValueLogic.Moment(operand) is null:
                                Add("'{0}': '{1}' is not a date, yyyy-MM-dd.", name, operand);
                                break;
                            case "Boolean" when operand is not ("true" or "false"):
                                Add("'{0}': the condition on '{1}' is yes or no.", name, other);
                                break;
                            case "Choice" when subject.Options?.Contains(operand, StringComparer.OrdinalIgnoreCase) != true:
                                Add("'{0}': '{1}' is not an option of '{2}'.", name, operand, other);
                                break;
                        }
                }
            }

            void Words(IReadOnlyDictionary<string, string>? texts)
            {
                foreach (var (language, message) in texts ?? new Dictionary<string, string>())
                {
                    if (!LanguageTag().IsMatch(language)) Add("'{0}': '{1}' is not a language code, such as en or ar.", name, language);
                    if (message is { Length: > MaxMessageLength }) Add("'{0}': a message has at most {1} characters.", name, MaxMessageLength);
                }
            }

            Condition(rules.VisibleWhen);
            Condition(rules.EnabledWhen);
            Condition(rules.RequiredWhen);

            if (rules.Pattern is { } pattern)
            {
                if (value.Kind is not ("Text" or "Url")) Add("'{0}': only text and web addresses have a pattern.", name);
                else if (pattern.Length > MaxPatternLength) Add("'{0}': the pattern is longer than {1} characters.", name, MaxPatternLength);
                else if (RuleChecks.PatternFor(pattern) is null)
                    Add("'{0}': the pattern can't be used. Check its brackets; look-arounds and back-references are not supported.", name);
            }

            if (rules.MinItems is not null || rules.MaxItems is not null)
            {
                if (!value.Multiple) Add("'{0}': only a list has a fewest or most number of values.", name);
                else if (rules.MinItems is < 1 or > MaxItemCount || rules.MaxItems is < 1 or > MaxItemCount || rules.MinItems > rules.MaxItems)
                    Add("'{0}': the number of values is 1 to {1}, and the fewest is not above the most.", name, MaxItemCount);
            }

            if (rules.Earliest is not null || rules.Latest is not null)
            {
                if (value.Kind is not ("Date" or "DateTime")) Add("'{0}': only dates have an earliest or latest day.", name);
                else
                {
                    var bad = false;
                    foreach (var day in new[] { rules.Earliest, rules.Latest })
                        if (day is not null && ValueLogic.Date(day) is null)
                        {
                            Add("'{0}': '{1}' is not a date, yyyy-MM-dd.", name, day);
                            bad = true;
                        }
                    if (!bad && ValueLogic.Date(rules.Earliest) > ValueLogic.Date(rules.Latest)) Add("'{0}': the earliest day is after the latest one.", name);
                }
            }

            if (rules.HasFileRules())
            {
                if (value.Kind != "Asset") Add("'{0}': only a file value has rules about its file.", name);
                else
                {
                    if (rules.Extensions is { Count: > 0 } extensions)
                    {
                        if (extensions.Count > MaxExtensions) Add("'{0}': at most {1} file extensions.", name, MaxExtensions);
                        foreach (var extension in extensions)
                            if (!FileExtension().IsMatch(extension ?? "")) Add("'{0}': '{1}' is not a file extension, such as .jpg.", name, extension ?? "");
                    }
                    if (rules.MinSize is < 1 || rules.MaxSize is < 1 || rules.MinSize > rules.MaxSize)
                        Add("'{0}': a file size is above zero, and the smallest is not above the largest.", name);
                    if (rules.MinWidth is < 1 or > MaxPixels || rules.MinHeight is < 1 or > MaxPixels)
                        Add("'{0}': a width or height is 1 to {1} pixels.", name, MaxPixels);
                }
            }

            if (rules.Compare is { Count: > 0 } comparisons)
            {
                if (comparisons.Count > MaxComparisons) Add("'{0}': a value is compared with at most {1} values.", name, MaxComparisons);
                foreach (var comparison in comparisons)
                {
                    Words(comparison?.Message);
                    if (string.IsNullOrWhiteSpace(comparison?.Other)) Add("'{0}': choose the value it is compared with.", name);
                    else if (comparison.Other == value.Key) Add("'{0}' can't be compared with itself.", name);
                    else if (!byKey.TryGetValue(comparison.Other, out var other)) Add("'{0}': it is compared with '{1}', but the field has no value with that key.", name, comparison.Other);
                    else if (!Comparable(value, other)) Add("'{0}' can't be compared with '{1}': they are not the same kind of value.", name, NameOf(other));
                    else if (!ComparisonsFor(value.Kind).Contains(comparison.Op)) Add("'{0}' can't be compared with '{1}' that way.", name, NameOf(other));
                }
            }

            foreach (var (rule, texts) in rules.Messages ?? new Dictionary<string, IReadOnlyDictionary<string, string>>())
            {
                if (!RuleMessages.All.Contains(rule)) Add("'{0}': there is no rule '{1}' to write a message for.", name, rule);
                Words(texts);
            }
        }

        Circles(values, byKey, problems);
        return problems;
    }

    /// <summary>Values whose visibility or formula leads back to themselves; each circle is reported once.</summary>
    private static void Circles(IReadOnlyList<LogicValue> values, Dictionary<string, LogicValue> byKey, List<RuleProblem> problems)
    {
        var state = new Dictionary<string, int>(StringComparer.Ordinal); // 1: on the path, 2: done
        var path = new List<LogicValue>();
        var reported = new HashSet<string>(StringComparer.Ordinal);
        void Visit(LogicValue value)
        {
            state[value.Key] = 1;
            path.Add(value);
            foreach (var key in ValueLogic.Dependencies(value))
            {
                if (key == value.Key || !byKey.TryGetValue(key, out var next)) continue;
                var seen = state.GetValueOrDefault(key);
                if (seen == 0) Visit(next);
                else if (seen == 1)
                {
                    var circle = path.Skip(path.FindIndex(v => v.Key == key)).ToList();
                    if (circle.Any(v => reported.Contains(v.Key))) continue;
                    foreach (var v in circle) reported.Add(v.Key);
                    problems.Add(new(value.Key, new RuleText("These values depend on each other in a circle: {0}. Change one of their rules.",
                        string.Join(" → ", circle.Append(circle[0]).Select(v => string.IsNullOrWhiteSpace(v.Label) ? v.Key : v.Label)))));
                }
            }
            path.RemoveAt(path.Count - 1);
            state[value.Key] = 2;
        }
        foreach (var value in values)
            if (state.GetValueOrDefault(value.Key) == 0) Visit(value);
    }
}
