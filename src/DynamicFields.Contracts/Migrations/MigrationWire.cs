using System.Text.Json;

namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// How stored values move from a field's previous published version (<see cref="FromVersion"/>) to the version that
/// carries this spec (proposal #22, decision Q11 a: declarative, stored with the field version). Content applies it to
/// every node made with <see cref="FromVersion"/> (<see cref="FieldMigration"/>), keeping a revision per changed post.
/// <see cref="Ops"/> run in order, each on the result of the one before.
/// </summary>
public sealed record FieldMigrationSpec(int FromVersion, IReadOnlyList<MigrationOp> Ops);

/// <summary>
/// One step of a <see cref="FieldMigrationSpec"/>. <see cref="Op"/> is one of <see cref="MigrationOps"/>:
/// <list type="bullet">
/// <item><c>rename</c>: the value at <see cref="From"/> gets the key of <see cref="To"/>, in place (same parent).</item>
/// <item><c>move</c>: the value at <see cref="From"/> goes to <see cref="To"/>, under another object if need be.</item>
/// <item><c>setDefault</c>: <see cref="Value"/> goes to <see cref="To"/> when nothing (or null) is there.</item>
/// <item><c>drop</c>: the value at <see cref="From"/> is removed.</item>
/// <item><c>split</c>: the value at <see cref="From"/> becomes several (<see cref="Into"/>): a text cut at
/// <see cref="Separator"/> (the last part keeps the rest), a list by position, an object by each part's
/// <see cref="SplitPart.From"/>.</item>
/// <item><c>convert</c>: the value at <see cref="From"/> becomes <see cref="Kind"/> (<see cref="MigrationKinds"/>).</item>
/// <item><c>wrap</c>: the node's children made with one of <see cref="Fields"/> (null: all of them; empty: none) go into a new
/// child of <see cref="Field"/> at <see cref="Version"/>, node id <see cref="NodeId"/>, where the first of them was. A node
/// that already has a child of <see cref="Field"/> is left as it is.</item>
/// </list>
/// A path is keys joined by <c>/</c> (<c>caption</c>, <c>image/alt</c>), in the node's content, or in its style when
/// <see cref="Scope"/> is <c>style</c>.
/// </summary>
public sealed record MigrationOp(
    string Op,
    string? From = null,
    string? To = null,
    JsonElement? Value = null,
    IReadOnlyList<SplitPart>? Into = null,
    string? Separator = null,
    string? Kind = null,
    string? Scope = null,
    IReadOnlyList<string>? Fields = null,
    string? Field = null,
    int? Version = null,
    string? NodeId = null);

/// <summary>One target of a <c>split</c>: the path it fills (<see cref="To"/>) and, when the value is an object, the key it takes from it.</summary>
public sealed record SplitPart(string To, string? From = null);

/// <summary>
/// One change a migration made to a node: <see cref="Op"/> is the operation's index in the spec, <see cref="Kind"/> its
/// name, <see cref="Path"/> a JSON Pointer into the node (<c>/content/caption</c>, <c>/children/2</c>) and
/// <see cref="To"/> where the value went, when it moved.
/// </summary>
public sealed record MigrationChange(int Op, string Kind, string Path, string? To = null);

/// <summary>
/// What a migration did: <see cref="Changed"/> when anything did; the <see cref="Changes"/> in the order they were made;
/// <see cref="Warnings"/>: what it could not do and left as it was (codes of <see cref="MigrationWarnings"/>).
/// </summary>
public sealed record MigrationReport(bool Changed, IReadOnlyList<MigrationChange> Changes, IReadOnlyList<ContentIssue> Warnings)
{
    public static MigrationReport None { get; } = new(false, [], []);
}

/// <summary>
/// The body of <c>POST /fields/{key}/migration/dry-run</c>: a spec and the nodes to try it on, made with the spec's
/// <see cref="FieldMigrationSpec.FromVersion"/>. No sample: DynamicFields makes one from that version, every value filled.
/// </summary>
public sealed record MigrationDryRun(FieldMigrationSpec Spec, IReadOnlyList<ContentNode>? Samples = null);

/// <summary>
/// One sample after the dry run: the migrated <see cref="Node"/>, what changed (<see cref="Report"/>) and what the target
/// version's checks say of its values (<see cref="Issues"/>: errors; <see cref="Warnings"/>: advice).
/// </summary>
public sealed record MigratedSample(ContentNode Node, MigrationReport Report, IReadOnlyList<ContentIssue> Issues, IReadOnlyList<ContentIssue> Warnings);

/// <summary>
/// The answer of <c>POST /fields/{key}/migration/dry-run</c>: the spec's check against the two versions
/// (<see cref="Check"/>, as <c>/migration/check</c> answers) and each sample migrated. Nothing is stored.
/// </summary>
public sealed record MigrationDryRunReport(ContentReport Check, IReadOnlyList<MigratedSample> Samples);

/// <summary>The operation names of <see cref="MigrationOp.Op"/>.</summary>
public static class MigrationOps
{
    public const string Rename = "rename", Move = "move", SetDefault = "setDefault", Drop = "drop", Split = "split", Convert = "convert", Wrap = "wrap";

    public static IReadOnlyList<string> All { get; } = [Rename, Move, SetDefault, Drop, Split, Convert, Wrap];
}

/// <summary>What <c>convert</c> turns a value into (<see cref="MigrationOp.Kind"/>).</summary>
public static class MigrationKinds
{
    /// <summary>A number or yes/no becomes its text (each item of a list too).</summary>
    public const string Text = "text";

    /// <summary>A whole number from a text or a number without decimals.</summary>
    public const string Integer = "integer";

    /// <summary>A number from a text (invariant: <c>1.5</c>).</summary>
    public const string Decimal = "decimal";

    /// <summary>Yes or no from <c>true</c>/<c>false</c> (any case) or 1/0.</summary>
    public const string Boolean = "boolean";

    /// <summary>One value becomes a list of it.</summary>
    public const string List = "list";

    /// <summary>A list becomes its first value (the rest is dropped, with a warning); an empty one, no value.</summary>
    public const string Single = "single";

    public static IReadOnlyList<string> All { get; } = [Text, Integer, Decimal, Boolean, List, Single];
}

/// <summary>Where a <see cref="MigrationOp"/>'s paths point (<see cref="MigrationOp.Scope"/>; null: content).</summary>
public static class MigrationScopes
{
    public const string Content = "content", Style = "style";
}

/// <summary>
/// The warnings <see cref="FieldMigration"/> reports (<see cref="ContentIssue.Code"/>), with their English text and its
/// <c>{name}</c> placeholders. DynamicFields' issue codes carry the same, with the Arabic.
/// </summary>
public static class MigrationWarnings
{
    public const string TargetTaken = "migration-target-taken";
    public const string TargetTakenText = "'{path}' already holds a value, so '{from}' was left where it is.";
    public const string NotObject = "migration-not-object";
    public const string NotObjectText = "'{path}' is not an object, so nothing can be put under it.";
    public const string NotSplittable = "migration-not-splittable";
    public const string NotSplittableText = "'{path}' cannot be split this way, so it was left as it is.";
    public const string SplitExtra = "migration-split-extra";
    public const string SplitExtraText = "'{path}' had {count} parts for {targets} targets; the rest was dropped.";
    public const string NotConvertible = "migration-not-convertible";
    public const string NotConvertibleText = "'{path}' could not be converted to {kind}, so it was left as it is.";
    public const string ListCut = "migration-list-cut";
    public const string ListCutText = "'{path}' held {count} values; only the first was kept.";

    internal static ContentIssue At(string code, string text, string path, params (string Name, string Value)[] args)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var message = text;
        foreach (var (name, value) in args)
        {
            values[name] = value;
            message = message.Replace("{" + name + "}", value, StringComparison.Ordinal);
        }
        return new ContentIssue(path, message, code, values);
    }
}
