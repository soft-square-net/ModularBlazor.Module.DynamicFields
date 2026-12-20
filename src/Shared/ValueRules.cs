// Shared, one source file for two assemblies: Core compiles it in its field namespace (a field version's values carry
// these rules, and the server applies them) and DynamicFields.Rendering in its own (the renderer and the editor in the
// browser), so a rule means the same on both sides. No dependencies beyond the BCL.
#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering.Logic;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// The rules of one value of a field, beyond its kind and its limits: how it is calculated, when it shows, when it can
/// be edited, when it is required, what it must look like and how it compares with the field's other values. Everything
/// is optional; a value without rules works as before. <see cref="ValueLogic"/> applies them.
/// </summary>
/// <param name="Formula">
/// Calculates the value from the field's other values (<see cref="ValueFormula"/>), e.g. <c>price * quantity</c>. A
/// calculated value is never typed: the editor shows it, and the server and the renderer compute it again. One Text,
/// Integer, Decimal, Boolean or Date value, not required.
/// </param>
/// <param name="VisibleWhen">
/// The value shows only while this holds. Hidden, it is not asked for, checked, saved or published, and it reads as empty
/// to other rules.
/// </param>
/// <param name="EnabledWhen">The value can be edited only while this holds. Otherwise it shows read-only and is not required or checked.</param>
/// <param name="RequiredWhen">The value is required while this holds (a value that is always required says so itself).</param>
/// <param name="Pattern">
/// A regular expression the whole text must match (Text and Url; each item of a list). Run without backtracking, so
/// look-arounds and back-references are not available.
/// </param>
/// <param name="MinItems">The fewest items a list that is not empty holds (a list only).</param>
/// <param name="MaxItems">The most items a list holds (a list only).</param>
/// <param name="Earliest">The first day a Date or DateTime value may be, <c>yyyy-MM-dd</c>.</param>
/// <param name="Latest">The last day a Date or DateTime value may be, <c>yyyy-MM-dd</c>.</param>
/// <param name="Compare">What the value must be compared with another value of the field, e.g. after the start date.</param>
/// <param name="Messages">
/// The field's own words for a problem, instead of the standard message: per rule (<see cref="RuleMessages"/>:
/// <c>required</c>, <c>minLength</c>, <c>pattern</c>, ...) and language (<c>en</c>, <c>ar</c>). <c>{label}</c> and the
/// rule's other placeholders (<c>{min}</c>, <c>{max}</c>) are filled in.
/// </param>
/// <param name="Extensions">
/// The file name extensions an Asset value takes, each with its dot (<c>.jpg</c>). This and the other file rules are
/// checked when the file's facts are known (<see cref="FileFacts"/>); a file nothing is known about passes.
/// </param>
/// <param name="MinSize">The smallest file, in bytes.</param>
/// <param name="MaxSize">The largest file, in bytes.</param>
/// <param name="MinWidth">The narrowest image, in pixels; a file without a size in pixels passes.</param>
/// <param name="MinHeight">The lowest image, in pixels; a file without a size in pixels passes.</param>
public sealed record ValueRules(
    string? Formula = null,
    ValueCondition? VisibleWhen = null,
    ValueCondition? EnabledWhen = null,
    ValueCondition? RequiredWhen = null,
    string? Pattern = null,
    int? MinItems = null,
    int? MaxItems = null,
    string? Earliest = null,
    string? Latest = null,
    IReadOnlyList<ValueComparison>? Compare = null,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>? Messages = null,
    IReadOnlyList<string>? Extensions = null,
    long? MinSize = null,
    long? MaxSize = null,
    int? MinWidth = null,
    int? MinHeight = null)
{
    /// <summary>Whether a rule asks something of the file itself.</summary>
    public bool HasFileRules() => Extensions is { Count: > 0 } || MinSize is not null || MaxSize is not null
        || MinWidth is not null || MinHeight is not null;

    /// <summary>Whether no rule is set.</summary>
    public bool IsEmpty() => Formula is null && VisibleWhen is null && EnabledWhen is null && RequiredWhen is null && Pattern is null
        && MinItems is null && MaxItems is null && Earliest is null && Latest is null && Compare is not { Count: > 0 } && Messages is not { Count: > 0 } && !HasFileRules();
}

/// <summary>
/// What is known of a file an Asset value names (a value holds only its id): its name, its size in bytes and, for an
/// image, its size in pixels. What is unknown is null and no rule about it applies.
/// </summary>
public sealed record FileFacts(string? Name = null, long? Size = null, int? Width = null, int? Height = null);

/// <summary>How the tests of a condition combine: all of them hold, or any one does.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ConditionMatch>))]
public enum ConditionMatch
{
    All,
    Any
}

/// <summary>A condition on the field's values: one or more tests, of which all or any must hold.</summary>
public sealed record ValueCondition(IReadOnlyList<ValueTest> Tests, ConditionMatch Match = ConditionMatch.All);

/// <summary>What a test asks of a value. For dates, greater is later: after, on or after, before, on or before.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TestOperator>))]
public enum TestOperator
{
    /// <summary>The value has something in it.</summary>
    IsSet,

    /// <summary>The value is empty (or hidden).</summary>
    IsEmpty,

    /// <summary>The value is one of the operands.</summary>
    Is,

    /// <summary>The value is none of the operands (an empty value is none of them).</summary>
    IsNot,

    /// <summary>More than the operand; for a date, after it.</summary>
    GreaterThan,

    /// <summary>The operand or more; for a date, on or after it.</summary>
    AtLeast,

    /// <summary>Less than the operand; for a date, before it.</summary>
    LessThan,

    /// <summary>The operand or less; for a date, on or before it.</summary>
    AtMost,

    /// <summary>A text contains the operand (letter case aside), or a list has it as an item.</summary>
    Contains
}

/// <summary>
/// One test of a condition: the value named by <see cref="Key"/> against <see cref="To"/>, written as text whatever the
/// value's kind (<c>"true"</c>, <c>"12.5"</c>, <c>"2026-12-31"</c>, a choice's option, a lookup item's key). IsSet and
/// IsEmpty take no operand; Is and IsNot take one or more.
/// </summary>
public sealed record ValueTest(string Key, TestOperator Op, IReadOnlyList<string>? To = null);

/// <summary>How a value must compare with another. For dates, greater is later.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ComparisonOperator>))]
public enum ComparisonOperator
{
    /// <summary>More than the other; for dates, after it.</summary>
    GreaterThan,

    /// <summary>The same as the other or more; for dates, on or after it.</summary>
    AtLeast,

    /// <summary>Less than the other; for dates, before it.</summary>
    LessThan,

    /// <summary>The same as the other or less; for dates, on or before it.</summary>
    AtMost,

    /// <summary>Equal to the other.</summary>
    Same,

    /// <summary>Not equal to the other.</summary>
    Different
}

/// <summary>
/// A rule relating a value to another value of the same field, checked when both are filled in: "end date must be after
/// start date" is <c>GreaterThan</c> <c>startDate</c> on the end date. <see cref="Message"/>: the field's own words for
/// the problem, per language; null: the standard message.
/// </summary>
public sealed record ValueComparison(ComparisonOperator Op, string Other, IReadOnlyDictionary<string, string>? Message = null);
