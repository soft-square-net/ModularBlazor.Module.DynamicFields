// Shared, one source file for two assemblies (see ValueRules.cs): the server applies a field's rules with it before it
// checks or publishes content, the renderer before it renders, and the editor on every change.
#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Logic;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// One value of a field as its rules read it: its key, its label, its kind (the name of a <c>PropertyKind</c>: Text,
/// Integer, Date, ...), whether it is a list, whether it is always required, its rules and a choice's options.
/// </summary>
public sealed record LogicValue(string Key, string Label, string Kind, bool Multiple = false, bool Required = false,
    ValueRules? Rules = null, IReadOnlyList<string>? Options = null);

/// <summary>
/// Applies a field's value rules to one content: which values show, which can be edited, which are required now, and
/// what the calculated ones are.
/// <para>
/// Values are read in dependency order (a calculated value after what it is calculated from, a conditional one after
/// what its condition tests), and a hidden value reads as empty to every other rule, so a total does not count a
/// discount that is not shown. Publishing refuses rules that go round in a circle; should one arrive anyway, the value
/// that closes it is read as it was sent.
/// </para>
/// </summary>
public static class ValueLogic
{
    /// <summary>The kinds a formula can calculate.</summary>
    public static IReadOnlyList<string> ComputableKinds { get; } = ["Text", "Integer", "Decimal", "Boolean", "Date"];

    private static readonly ConcurrentDictionary<string, ValueFormula?> Formulas = new(StringComparer.Ordinal);

    /// <summary>Whether any of a field's values has a rule. Without one there is nothing to apply.</summary>
    public static bool HasRules(IEnumerable<LogicValue> values) => values.Any(v => v.Rules is { } rules && !rules.IsEmpty());

    /// <summary>The parsed formula, or null when it has a mistake. Kept: the same formulas are read on every check.</summary>
    public static ValueFormula? FormulaOf(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        if (Formulas.Count > 4000) Formulas.Clear();
        return Formulas.GetOrAdd(text, t => ValueFormula.TryParse(t, out var formula, out _) ? formula : null);
    }

    /// <summary>The keys whose values decide what <paramref name="value"/> is: what its formula reads and what its visibility tests.</summary>
    public static IReadOnlyList<string> Dependencies(LogicValue value)
    {
        var keys = new List<string>();
        foreach (var test in value.Rules?.VisibleWhen?.Tests ?? [])
            if (test?.Key is { } key && !keys.Contains(key)) keys.Add(key);
        foreach (var key in FormulaOf(value.Rules?.Formula)?.References ?? [])
            if (!keys.Contains(key)) keys.Add(key);
        return keys;
    }

    /// <summary>A content's values with their rules applied.</summary>
    public static LogicState Evaluate(IReadOnlyList<LogicValue> values, JsonElement content)
    {
        ArgumentNullException.ThrowIfNull(values);
        var byKey = new Dictionary<string, LogicValue>(StringComparer.Ordinal);
        foreach (var value in values) byKey.TryAdd(value.Key, value);

        var effective = new Dictionary<string, JsonElement?>(StringComparer.Ordinal);
        JsonElement? Get(string key) => effective.TryGetValue(key, out var known) ? known : byKey.ContainsKey(key) ? Raw(content, key) : null;

        var hidden = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in InOrder(values, byKey))
        {
            if (value.Rules?.VisibleWhen is { } shown && !Holds(shown, byKey, Get))
            {
                hidden.Add(value.Key);
                effective[value.Key] = null;
            }
            else if (value.Rules?.Formula is { } formula) effective[value.Key] = Calculate(value, formula, byKey, Get);
            else effective[value.Key] = Raw(content, value.Key);
        }

        var disabled = new HashSet<string>(StringComparer.Ordinal);
        var required = new HashSet<string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (hidden.Contains(value.Key) || value.Rules?.Formula is not null) continue;
            if (value.Rules?.EnabledWhen is { } editable && !Holds(editable, byKey, Get))
            {
                disabled.Add(value.Key);
                continue;
            }
            if (value.Required || (value.Rules?.RequiredWhen is { } needed && Holds(needed, byKey, Get))) required.Add(value.Key);
        }
        return new LogicState(values, byKey, effective, hidden, disabled, required);
    }

    /// <summary>Whether a condition holds, reading values with <paramref name="get"/> (null: empty).</summary>
    private static bool Holds(ValueCondition condition, Dictionary<string, LogicValue> byKey, Func<string, JsonElement?> get)
    {
        var tests = condition.Tests ?? [];
        if (tests.Count == 0) return true;
        return condition.Match == ConditionMatch.Any
            ? tests.Any(t => Passes(t, byKey, get))
            : tests.All(t => Passes(t, byKey, get));
    }

    private static bool Passes(ValueTest test, Dictionary<string, LogicValue> byKey, Func<string, JsonElement?> get)
    {
        if (test?.Key is null || !byKey.TryGetValue(test.Key, out var subject)) return false;
        var items = Items(subject, get(test.Key));
        var operands = test.To ?? [];
        switch (test.Op)
        {
            case TestOperator.IsSet:
                return items.Count > 0;
            case TestOperator.IsEmpty:
                return items.Count == 0;
            case TestOperator.Is:
                return items.Any(i => operands.Any(o => Equal(subject.Kind, i, o)));
            case TestOperator.IsNot:
                return !items.Any(i => operands.Any(o => Equal(subject.Kind, i, o)));
            case TestOperator.Contains:
                if (!subject.Multiple && subject.Kind is "Text" or "RichText" or "Url")
                    return items.Any(i => operands.Any(o => o is { Length: > 0 } && i.Contains(o.Trim(), StringComparison.OrdinalIgnoreCase)));
                return items.Any(i => operands.Any(o => Equal(subject.Kind, i, o)));
            default:
                if (items.Count == 0 || operands.Count == 0 || Order(subject.Kind, items[0], operands[0]) is not { } order) return false;
                return test.Op switch
                {
                    TestOperator.GreaterThan => order > 0,
                    TestOperator.AtLeast => order >= 0,
                    TestOperator.LessThan => order < 0,
                    _ => order <= 0
                };
        }
    }

    /// <summary>A value as the texts its tests compare: a list's items, a lookup item's key, rich text without its markup.</summary>
    private static List<string> Items(LogicValue value, JsonElement? json)
    {
        var items = new List<string>();
        if (json is not { } present)
        {
            // A yes/no value nobody ticked is no.
            if (value is { Kind: "Boolean", Multiple: false }) items.Add("false");
            return items;
        }
        if (present.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in present.EnumerateArray())
                if (!IsBlank(item)) items.Add(Scalar(value.Kind, item));
        }
        else items.Add(Scalar(value.Kind, present));
        return items;
    }

    private static string Scalar(string kind, JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => kind == "RichText" ? PlainText(value.GetString() ?? "") : (value.GetString() ?? "").Trim(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Object when Member(value, "key") is { } key => key,
        _ => value.GetRawText()
    };

    private static string? Member(JsonElement value, string name) =>
        value.TryGetProperty(name, out var member) && member.ValueKind == JsonValueKind.String ? member.GetString() : null;

    private static bool Equal(string kind, string value, string operand)
    {
        var other = (operand ?? "").Trim();
        switch (kind)
        {
            case "Integer" or "Decimal" or "Date" or "DateTime":
                return Order(kind, value, other) is { } order ? order == 0 : string.Equals(value, other, StringComparison.Ordinal);
            case "Boolean" or "Text" or "RichText" or "Url" or "Choice":
                return string.Equals(value.Trim(), other, StringComparison.OrdinalIgnoreCase);
            default:
                return string.Equals(value, other, StringComparison.Ordinal);
        }
    }

    /// <summary>How a number or a date stands to an operand: negative, zero or positive; null when they do not compare.</summary>
    private static int? Order(string kind, string value, string operand)
    {
        switch (kind)
        {
            case "Integer" or "Decimal":
                return Number(value) is { } a && Number(operand) is { } b ? a.CompareTo(b) : null;
            case "Date":
                return Date(value) is { } c && Date(operand) is { } d ? c.CompareTo(d) : null;
            case "DateTime":
                if (Moment(value) is not { } moment) return null;
                if (Date(operand) is { } day) return DateOnly.FromDateTime(moment.DateTime).CompareTo(day);
                return Moment(operand) is { } other ? moment.CompareTo(other) : null;
            default:
                return null;
        }
    }

    internal static decimal? Number(string? text) =>
        decimal.TryParse(text?.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n : null;

    internal static DateOnly? Date(string? text) =>
        DateOnly.TryParseExact(text?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    internal static DateTimeOffset? Moment(string? text) =>
        text is { Length: > 10 } && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var m) ? m : null;

    /// <summary>The value as it was sent; null when there is none or it is empty.</summary>
    private static JsonElement? Raw(JsonElement content, string key) =>
        content.ValueKind == JsonValueKind.Object && content.TryGetProperty(key, out var value) && !IsBlank(value) ? value : null;

    private static bool IsBlank(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Undefined or JsonValueKind.Null => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(value.GetString()),
        JsonValueKind.Array => value.EnumerateArray().All(IsBlank),
        _ => false
    };

    private static JsonElement? Calculate(LogicValue value, string text, Dictionary<string, LogicValue> byKey, Func<string, JsonElement?> get)
    {
        if (FormulaOf(text) is not { } formula) return null;
        var result = formula.Evaluate(key => byKey.TryGetValue(key, out var source) ? ForFormula(source, get(key)) : null);
        switch (value.Kind)
        {
            case "Text":
                var words = ValueFormula.ToText(result);
                return string.IsNullOrWhiteSpace(words) ? null : JsonSerializer.SerializeToElement(words);
            case "Integer":
                if (ValueFormula.ToNumber(result) is not { } whole) return null;
                whole = Math.Round(whole, 0, MidpointRounding.AwayFromZero);
                return whole is >= long.MinValue and <= long.MaxValue ? JsonSerializer.SerializeToElement((long)whole) : null;
            case "Decimal":
                return ValueFormula.ToNumber(result) is { } number
                    ? JsonSerializer.SerializeToElement(decimal.Parse(ValueFormula.Number(number), CultureInfo.InvariantCulture))
                    : null;
            case "Boolean":
                return JsonSerializer.SerializeToElement(ValueFormula.Truthy(result));
            case "Date":
                return ValueFormula.ToDate(result) is { } date
                    ? JsonSerializer.SerializeToElement(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
                    : null;
            default:
                return null;
        }
    }

    private static object? ForFormula(LogicValue value, JsonElement? json)
    {
        if (json is not { } present) return value is { Kind: "Boolean", Multiple: false } ? false : null;
        if (present.ValueKind == JsonValueKind.Array)
            return present.EnumerateArray().Where(i => !IsBlank(i)).Select(i => FormulaScalar(value.Kind, i)).ToList();
        return FormulaScalar(value.Kind, present);
    }

    private static object? FormulaScalar(string kind, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Number:
                return value.TryGetDecimal(out var number) ? number : null;
            case JsonValueKind.True:
                return true;
            case JsonValueKind.False:
                return false;
            case JsonValueKind.Object:
                // A lookup item or a referenced post reads as its text.
                return Member(value, "text") ?? Member(value, "key");
            case JsonValueKind.String:
                var text = value.GetString() ?? "";
                return kind switch
                {
                    "Integer" or "Decimal" => Number(text) is { } n ? n : text,
                    "Date" => Date(text) is { } d ? d : text,
                    "DateTime" => Moment(text) is { } m ? m : text,
                    "RichText" => PlainText(text),
                    _ => text
                };
            default:
                return null;
        }
    }

    private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "p", "br", "div", "li", "ul", "ol", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "td", "th", "tr", "table", "hr", "figure", "figcaption", "pre"
    };

    /// <summary>Rich text without its markup, one space where a paragraph or a line ended.</summary>
    internal static string PlainText(string html)
    {
        if (html.IndexOf('<') < 0 && html.IndexOf('&') < 0) return html.Trim();
        var text = new StringBuilder(html.Length);
        for (var i = 0; i < html.Length; i++)
        {
            if (html[i] != '<')
            {
                text.Append(html[i]);
                continue;
            }
            var end = html.IndexOf('>', i);
            if (end < 0) break;
            var name = html[(i + 1)..end].TrimStart('/').Split([' ', '/', '\t', '\r', '\n'], 2)[0];
            if (BlockTags.Contains(name)) text.Append(' ');
            i = end;
        }
        return string.Join(' ', WebUtility.HtmlDecode(text.ToString()).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    /// <summary>The values with what each depends on before it; a circle is cut where it closes.</summary>
    private static List<LogicValue> InOrder(IReadOnlyList<LogicValue> values, Dictionary<string, LogicValue> byKey)
    {
        var order = new List<LogicValue>(values.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Visit(LogicValue value)
        {
            if (!seen.Add(value.Key)) return;
            foreach (var key in Dependencies(value))
                if (byKey.TryGetValue(key, out var before)) Visit(before);
            order.Add(value);
        }
        foreach (var value in values) Visit(value);
        return order;
    }
}

/// <summary>What a field's rules make of one content (<see cref="ValueLogic.Evaluate"/>).</summary>
public sealed class LogicState
{
    private readonly Dictionary<string, LogicValue> _byKey;
    private readonly Dictionary<string, JsonElement?> _effective;
    private readonly HashSet<string> _hidden;
    private readonly HashSet<string> _disabled;
    private readonly HashSet<string> _required;

    internal LogicState(IReadOnlyList<LogicValue> values, Dictionary<string, LogicValue> byKey, Dictionary<string, JsonElement?> effective,
        HashSet<string> hidden, HashSet<string> disabled, HashSet<string> required)
    {
        Values = values;
        _byKey = byKey;
        _effective = effective;
        _hidden = hidden;
        _disabled = disabled;
        _required = required;
    }

    /// <summary>The field's values, in the field's order.</summary>
    public IReadOnlyList<LogicValue> Values { get; }

    public bool IsVisible(string key) => !_hidden.Contains(key);

    /// <summary>The value shows, but its condition for editing does not hold.</summary>
    public bool IsDisabled(string key) => _disabled.Contains(key);

    /// <summary>The value shows and its rules apply: it is neither hidden nor disabled.</summary>
    public bool IsActive(string key) => !_hidden.Contains(key) && !_disabled.Contains(key);

    /// <summary>The value must be filled in now: always required or its condition holds, and it shows and can be edited.</summary>
    public bool IsRequired(string key) => _required.Contains(key);

    public bool IsCalculated(string key) => _byKey.TryGetValue(key, out var value) && value.Rules?.Formula is not null;

    /// <summary>The value as the rules leave it: null when empty or hidden, the result for a calculated one.</summary>
    public JsonElement? Get(string key) => _effective.TryGetValue(key, out var value) ? value : null;

    /// <summary>
    /// The content as the rules leave it: hidden values out, calculated values computed, everything else as it was sent.
    /// The same element when nothing changes.
    /// </summary>
    public JsonElement Apply(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Object) return content;
        if (_hidden.Count == 0 && !Values.Any(v => v.Rules?.Formula is not null)) return content;
        var result = new JsonObject();
        foreach (var member in content.EnumerateObject())
        {
            if (_byKey.ContainsKey(member.Name) && (_hidden.Contains(member.Name) || IsCalculated(member.Name))) continue;
            result[member.Name] = JsonNode.Parse(member.Value.GetRawText());
        }
        foreach (var value in Values)
            if (value.Rules?.Formula is not null && Get(value.Key) is { } calculated)
                result[value.Key] = JsonNode.Parse(calculated.GetRawText());
        return JsonSerializer.SerializeToElement(result);
    }
}

/// <summary>A problem a rule finds in a content: the value, the item of a list, the issue code and its message's arguments.</summary>
/// <param name="Message">A comparison's own message per language; null: the code's message, or the value's own for the code.</param>
public sealed record RuleFinding(string Key, int? Item, string Code, IReadOnlyDictionary<string, string> Args,
    IReadOnlyDictionary<string, string>? Message = null);

/// <summary>The codes of the problems rules find, with their standard messages in English. A code is never renamed.</summary>
public static class RuleCodes
{
    public const string Required = "required";
    public const string Pattern = "pattern";
    public const string MinItems = "min-items";
    public const string MaxItems = "max-items";
    public const string Earliest = "earliest";
    public const string Latest = "latest";
    public const string After = "after";
    public const string OnOrAfter = "on-or-after";
    public const string Before = "before";
    public const string OnOrBefore = "on-or-before";
    public const string GreaterThan = "greater-than";
    public const string AtLeast = "at-least";
    public const string LessThan = "less-than";
    public const string AtMost = "at-most";
    public const string SameAs = "same-as";
    public const string DifferentFrom = "different-from";
    public const string FileType = "file-type";
    public const string FileTooSmall = "file-too-small";
    public const string FileTooLarge = "file-too-large";
    public const string ImageTooNarrow = "image-too-narrow";
    public const string ImageTooShort = "image-too-short";

    /// <summary>The standard English message of each code, with <c>{label}</c>, <c>{other}</c>, <c>{min}</c> and <c>{max}</c>.</summary>
    public static IReadOnlyDictionary<string, string> Texts { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Required] = "{label} is required.",
        [Pattern] = "{label} is not in the expected format.",
        [MinItems] = "{label} needs at least {min} values.",
        [MaxItems] = "{label} takes at most {max} values.",
        [Earliest] = "{label} is on or after {min}.",
        [Latest] = "{label} is on or before {max}.",
        [After] = "{label} must be after {other}.",
        [OnOrAfter] = "{label} must be on or after {other}.",
        [Before] = "{label} must be before {other}.",
        [OnOrBefore] = "{label} must be on or before {other}.",
        [GreaterThan] = "{label} must be more than {other}.",
        [AtLeast] = "{label} must be at least {other}.",
        [LessThan] = "{label} must be less than {other}.",
        [AtMost] = "{label} must be at most {other}.",
        [SameAs] = "{label} must be the same as {other}.",
        [DifferentFrom] = "{label} must be different from {other}.",
        [FileType] = "{label} takes only {extensions}.",
        [FileTooSmall] = "{label} must be at least {min}.",
        [FileTooLarge] = "{label} must be at most {max}.",
        [ImageTooNarrow] = "{label} needs at least {min} px width.",
        [ImageTooShort] = "{label} needs at least {min} px height."
    };
}

/// <summary>Checks a content's values against its field's rules (the limits of the kinds are the engines').</summary>
public static class RuleChecks
{
    private static readonly ConcurrentDictionary<string, Regex?> Patterns = new(StringComparer.Ordinal);

    /// <summary>A rule's pattern, anchored to the whole text and run without backtracking; null when it can't be used.</summary>
    public static Regex? PatternFor(string pattern)
    {
        if (Patterns.Count > 4000) Patterns.Clear();
        return Patterns.GetOrAdd(pattern, p =>
        {
            try
            {
                _ = new Regex(p, RegexOptions.NonBacktracking); // on its own first: "a)(b" must not pass inside the anchors
                return new Regex(@"\A(?:" + p + @")\z", RegexOptions.NonBacktracking | RegexOptions.CultureInvariant);
            }
            catch (Exception e) when (e is ArgumentException or NotSupportedException)
            {
                return null;
            }
        });
    }

    /// <summary>Every problem the rules find in the values that show and can be edited, in the field's order.</summary>
    public static IReadOnlyList<RuleFinding> Check(LogicState state, Func<string, FileFacts?>? files = null)
    {
        ArgumentNullException.ThrowIfNull(state);
        var found = new List<RuleFinding>();
        foreach (var value in state.Values)
        {
            if (!state.IsActive(value.Key)) continue;
            if (state.Get(value.Key) is not { } json)
            {
                if (state.IsRequired(value.Key)) found.Add(new(value.Key, null, RuleCodes.Required, Args(value)));
                continue;
            }
            if (value.Rules is not { } rules) continue;

            var items = new List<(int? Index, JsonElement Value)>();
            if (json.ValueKind == JsonValueKind.Array)
            {
                var i = 0;
                foreach (var item in json.EnumerateArray()) items.Add((i++, item));
            }
            else items.Add((null, json));

            if (value.Multiple && json.ValueKind == JsonValueKind.Array)
            {
                var count = items.Count(i => i.Value.ValueKind != JsonValueKind.Null && !(i.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(i.Value.GetString())));
                if (rules.MinItems is { } min && count < min) found.Add(new(value.Key, null, RuleCodes.MinItems, Args(value, ("min", Text(min)))));
                if (rules.MaxItems is { } max && count > max) found.Add(new(value.Key, null, RuleCodes.MaxItems, Args(value, ("max", Text(max)))));
            }

            if (files is not null && value.Kind == "Asset" && rules.HasFileRules())
                foreach (var (index, item) in items)
                    if (item.ValueKind == JsonValueKind.String && item.GetString()!.Trim() is { Length: > 0 } id && files(id) is { } facts)
                        CheckFile(value, rules, index, facts, found);

            if (rules.Pattern is { } pattern && value.Kind is "Text" or "Url" && PatternFor(pattern) is { } regex)
                foreach (var (index, item) in items)
                    if (item.ValueKind == JsonValueKind.String && item.GetString()!.Trim() is { Length: > 0 } text && !regex.IsMatch(text))
                        found.Add(new(value.Key, index, RuleCodes.Pattern, Args(value)));

            if (value.Kind is "Date" or "DateTime" && (rules.Earliest is not null || rules.Latest is not null))
                foreach (var (index, item) in items)
                {
                    if (DayOf(value.Kind, item) is not { } day) continue;
                    if (ValueLogic.Date(rules.Earliest) is { } first && day < first) found.Add(new(value.Key, index, RuleCodes.Earliest, Args(value, ("min", rules.Earliest!))));
                    if (ValueLogic.Date(rules.Latest) is { } last && day > last) found.Add(new(value.Key, index, RuleCodes.Latest, Args(value, ("max", rules.Latest!))));
                }

            if (value.Multiple) continue;
            foreach (var comparison in rules.Compare ?? [])
            {
                var other = state.Values.FirstOrDefault(v => v.Key == comparison.Other);
                if (other is null || other.Multiple || state.Get(other.Key) is not { } theirs) continue;
                if (Satisfied(value, json, comparison.Op, other, theirs) == false)
                    found.Add(new(value.Key, null, CodeOf(value.Kind, comparison.Op), Args(value, ("other", other.Label)), comparison.Message));
            }
        }
        return found;
    }

    /// <summary>The code of a comparison that does not hold, by the kind compared: dates say after and before.</summary>
    public static string CodeOf(string kind, ComparisonOperator op)
    {
        var dates = kind is "Date" or "DateTime";
        return op switch
        {
            ComparisonOperator.GreaterThan => dates ? RuleCodes.After : RuleCodes.GreaterThan,
            ComparisonOperator.AtLeast => dates ? RuleCodes.OnOrAfter : RuleCodes.AtLeast,
            ComparisonOperator.LessThan => dates ? RuleCodes.Before : RuleCodes.LessThan,
            ComparisonOperator.AtMost => dates ? RuleCodes.OnOrBefore : RuleCodes.AtMost,
            ComparisonOperator.Same => RuleCodes.SameAs,
            _ => RuleCodes.DifferentFrom
        };
    }

    /// <summary>Whether two values stand as the comparison says; null when one is not of its kind (the kind's own check reports that).</summary>
    private static bool? Satisfied(LogicValue value, JsonElement mine, ComparisonOperator op, LogicValue other, JsonElement theirs)
    {
        int? order = null;
        switch (RuleValidation.Family(value.Kind))
        {
            case "number":
                if (NumberOf(mine) is { } a && NumberOf(theirs) is { } b) order = a.CompareTo(b);
                break;
            case "date":
                if (value.Kind == "DateTime" && other.Kind == "DateTime")
                {
                    if (MomentOf(mine) is { } m && MomentOf(theirs) is { } n) order = m.CompareTo(n);
                }
                else if (DayOf(value.Kind, mine) is { } d && DayOf(other.Kind, theirs) is { } e) order = d.CompareTo(e);
                break;
            case "text":
                if (mine.ValueKind == JsonValueKind.String && theirs.ValueKind == JsonValueKind.String)
                    order = string.Compare(mine.GetString()!.Trim(), theirs.GetString()!.Trim(), StringComparison.OrdinalIgnoreCase);
                break;
            case "boolean":
                if (mine.ValueKind is JsonValueKind.True or JsonValueKind.False && theirs.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    order = mine.GetBoolean().CompareTo(theirs.GetBoolean());
                break;
        }
        if (order is not { } result) return null;
        return op switch
        {
            ComparisonOperator.GreaterThan => result > 0,
            ComparisonOperator.AtLeast => result >= 0,
            ComparisonOperator.LessThan => result < 0,
            ComparisonOperator.AtMost => result <= 0,
            ComparisonOperator.Same => result == 0,
            _ => result != 0
        };
    }

    private static decimal? NumberOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var n) ? n : null;

    private static DateTimeOffset? MomentOf(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? ValueLogic.Moment(value.GetString()) : null;

    private static DateOnly? DayOf(string kind, JsonElement value)
    {
        if (value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        if (kind == "DateTime") return ValueLogic.Moment(text) is { } moment ? DateOnly.FromDateTime(moment.DateTime) : null;
        return ValueLogic.Date(text);
    }

    /// <summary>The file rules one file breaks; a fact that is unknown breaks none.</summary>
    public static void CheckFile(LogicValue value, ValueRules rules, int? item, FileFacts file, ICollection<RuleFinding> found)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(found);
        void Add(string code, string name, string argument) => found.Add(new(value.Key, item, code, Args(value, (name, argument))));

        if (rules.Extensions is { Count: > 0 } extensions && !string.IsNullOrWhiteSpace(file.Name)
            && !extensions.Any(e => file.Name.Trim().EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            Add(RuleCodes.FileType, "extensions", string.Join(", ", extensions));
        if (file.Size is { } size)
        {
            if (rules.MinSize is { } smallest && size < smallest) Add(RuleCodes.FileTooSmall, "min", SizeText(smallest));
            if (rules.MaxSize is { } largest && size > largest) Add(RuleCodes.FileTooLarge, "max", SizeText(largest));
        }
        if (file.Width is > 0 and var width && rules.MinWidth is { } narrowest && width < narrowest)
            Add(RuleCodes.ImageTooNarrow, "min", Text(narrowest));
        if (file.Height is > 0 and var height && rules.MinHeight is { } lowest && height < lowest)
            Add(RuleCodes.ImageTooShort, "min", Text(lowest));
    }

    /// <summary>A size in bytes as it reads: <c>500 B</c>, <c>200 KB</c>, <c>1.5 MB</c> (1 KB is 1024 bytes).</summary>
    public static string SizeText(long bytes) => bytes switch
    {
        < 1024 => bytes.ToString(CultureInfo.InvariantCulture) + " B",
        < 1024 * 1024 => (bytes / 1024m).ToString("0.##", CultureInfo.InvariantCulture) + " KB",
        _ => (bytes / (1024m * 1024m)).ToString("0.##", CultureInfo.InvariantCulture) + " MB"
    };

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);

    private static Dictionary<string, string> Args(LogicValue value, params (string Name, string Value)[] more)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["label"] = value.Label };
        foreach (var (name, text) in more) args[name] = text;
        return args;
    }
}

/// <summary>The field's own words for a problem (<see cref="ValueRules.Messages"/>, <see cref="ValueComparison.Message"/>).</summary>
public static class RuleMessages
{
    public const string Required = "required";
    public const string MinLength = "minLength";
    public const string MaxLength = "maxLength";
    public const string Minimum = "minimum";
    public const string Maximum = "maximum";
    public const string Pattern = "pattern";
    public const string MinItems = "minItems";
    public const string MaxItems = "maxItems";
    public const string Earliest = "earliest";
    public const string Latest = "latest";
    public const string FileType = "fileType";
    public const string FileTooSmall = "minSize";
    public const string FileTooLarge = "maxSize";
    public const string ImageTooNarrow = "minWidth";
    public const string ImageTooShort = "minHeight";

    /// <summary>Every rule a value can have its own message for.</summary>
    public static IReadOnlyList<string> All { get; } =
        [Required, MinLength, MaxLength, Minimum, Maximum, Pattern, MinItems, MaxItems, Earliest, Latest,
            FileType, FileTooSmall, FileTooLarge, ImageTooNarrow, ImageTooShort];

    /// <summary>The rule an issue code belongs to, or null when the code takes no message of the field's.</summary>
    public static string? RuleOf(string? code) => code switch
    {
        "required" or "list-empty" => Required,
        "min-length" => MinLength,
        "max-length" => MaxLength,
        "minimum" => Minimum,
        "maximum" => Maximum,
        "pattern" => Pattern,
        "min-items" => MinItems,
        "max-items" or "too-many-values" => MaxItems,
        "earliest" => Earliest,
        "latest" => Latest,
        "file-type" => FileType,
        "file-too-small" => FileTooSmall,
        "file-too-large" => FileTooLarge,
        "image-too-narrow" => ImageTooNarrow,
        "image-too-short" => ImageTooShort,
        _ => null
    };

    /// <summary>The value's own message for an issue code in <paramref name="culture"/>, its placeholders filled; null when it has none.</summary>
    public static string? For(LogicValue value, string? code, IReadOnlyDictionary<string, string>? args, CultureInfo culture)
    {
        if (value.Rules?.Messages is not { } messages || RuleOf(code) is not { } rule || !messages.TryGetValue(rule, out var texts)) return null;
        return Of(texts, args, culture);
    }

    /// <summary>A message kept per language, in <paramref name="culture"/> (else its language, else English, else any), filled; null when there is none.</summary>
    public static string? Of(IReadOnlyDictionary<string, string>? texts, IReadOnlyDictionary<string, string>? args, CultureInfo culture)
    {
        if (texts is null || texts.Count == 0) return null;
        string? found = null;
        foreach (var tag in new[] { culture.Name, culture.TwoLetterISOLanguageName, "en" })
        {
            found = texts.FirstOrDefault(t => string.Equals(t.Key, tag, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(t.Value)).Value;
            if (found is not null) break;
        }
        found ??= texts.Values.FirstOrDefault(t => !string.IsNullOrWhiteSpace(t));
        return found is null ? null : Fill(found, args);
    }

    /// <summary><paramref name="template"/> with each <c>{name}</c> of <paramref name="args"/> replaced; other braces stay.</summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string>? args)
    {
        if (args is null) return template;
        var text = template;
        foreach (var (name, value) in args) text = text.Replace("{" + name + "}", value, StringComparison.Ordinal);
        return text;
    }
}
