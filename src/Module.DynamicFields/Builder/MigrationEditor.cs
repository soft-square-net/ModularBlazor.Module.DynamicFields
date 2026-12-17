using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Builder;

/// <summary>
/// What the migration step of the field builder edits (proposal #22): the spec's operations as rows, the keys each one
/// may pick (the old version's for what it reads, the draft's for what it writes: never typed), and the default a
/// <c>setDefault</c> writes, read as the target value's kind. <c>wrap</c> is made by the body upgrade, not here: a spec
/// that has one keeps it, shown read-only.
/// </summary>
public static class MigrationEditor
{
    /// <summary>The operations the editor offers, in its order.</summary>
    public static IReadOnlyList<string> Ops { get; } = ["rename", "move", "setDefault", "drop", "split", "convert"];

    /// <summary>What <c>convert</c> may turn a value into.</summary>
    public static IReadOnlyList<string> Kinds { get; } = ["text", "integer", "decimal", "boolean", "list", "single"];

    /// <summary>A key and its label, for a picker.</summary>
    public sealed record KeyOption(string Key, string Label);

    /// <summary>The keys the old version has, in its order (content values, or style values).</summary>
    public static IReadOnlyList<KeyOption> OldKeys(FieldSnapshot? old, string scope) =>
        old is null ? []
        : scope == "style" ? [.. old.Style.Select(s => new KeyOption(s.Key, s.Label))]
        : [.. old.Properties.Select(p => new KeyOption(p.Key, p.Label))];

    /// <summary>The keys the draft has, in its order.</summary>
    public static IReadOnlyList<KeyOption> NewKeys(FieldBuilderState state, string scope) =>
        scope == "style"
            ? [.. state.Style.Where(s => s.Key.Trim().Length > 0).Select(s => new KeyOption(s.Key.Trim(), s.Label))]
            : [.. state.Properties.Where(p => p.Key.Trim().Length > 0).Select(p => new KeyOption(p.Key.Trim(), p.Label))];

    /// <summary>Whether an operation reads a value (<c>from</c>), writes one (<c>to</c>), and its other members.</summary>
    public static bool Reads(string op) => op is "rename" or "move" or "drop" or "split" or "convert";

    public static bool Writes(string op) => op is "rename" or "move" or "setDefault";

    /// <summary>A new operation of <paramref name="op"/>, with what it needs set to nothing yet.</summary>
    public static MigrationOp New(string op) => new() { Op = op, Into = op == "split" ? [] : null, Kind = op == "convert" ? "text" : null };

    /// <summary>
    /// A first spec from the differences: each old value the draft lacks is dropped, and each required value the old
    /// version lacked gets a default to fill in. The editor offers it when there is no spec yet; the author then turns a
    /// drop and a default into a rename where a value only changed its key.
    /// </summary>
    public static FieldMigrationSpec Suggest(FieldSnapshot old, FieldBuilderState state)
    {
        var newKeys = NewKeys(state, "content").Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        var oldKeys = old.Properties.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        List<MigrationOp> ops = [];
        ops.AddRange(old.Properties.Where(p => !newKeys.Contains(p.Key)).Select(p => new MigrationOp { Op = "drop", From = p.Key }));
        var newStyle = NewKeys(state, "style").Select(k => k.Key).ToHashSet(StringComparer.Ordinal);
        ops.AddRange(old.Style.Where(s => !newStyle.Contains(s.Key)).Select(s => new MigrationOp { Op = "drop", From = s.Key, Scope = "style" }));
        // A calculated value, and one that is required only while it shows or can be edited, needs no default.
        ops.AddRange(state.Properties.Where(p => p.Required && !p.Rules.Calculated && !p.Rules.Visible.On && !p.Rules.Enabled.On
                && p.Key.Trim().Length > 0 && !oldKeys.Contains(p.Key.Trim()))
            .Select(p => new MigrationOp { Op = "setDefault", To = p.Key.Trim() }));
        return new FieldMigrationSpec { FromVersion = old.Version, Ops = ops };
    }

    /// <summary>The draft's value of <paramref name="key"/>, when it has one.</summary>
    public static FieldBuilderState.PropertyRow? Target(FieldBuilderState state, string? key) =>
        key is null ? null : state.Properties.FirstOrDefault(p => p.Key.Trim() == key);

    /// <summary>
    /// The text an author typed as a default, as a value of the target's kind: a number, yes or no, a list of one, or the
    /// text itself; null when it is not one (the server's check then names it).
    /// </summary>
    public static JsonElement? DefaultValue(FieldBuilderState.PropertyRow? target, string? text)
    {
        if (text is null) return null;
        object? value = target?.Kind switch
        {
            PropertyKind.Integer => long.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null,
            PropertyKind.Decimal => decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null,
            PropertyKind.Boolean => bool.TryParse(text.Trim(), out var b) ? b : null,
            _ => text
        };
        if (value is null) return null;
        return target?.Multiple == true ? JsonSerializer.SerializeToElement(new[] { value }) : JsonSerializer.SerializeToElement(value);
    }

    /// <summary>A default as the text its editor shows (a list of one shows its value).</summary>
    public static string DefaultText(JsonElement? value) => value switch
    {
        null => "",
        { ValueKind: JsonValueKind.String } v => v.GetString() ?? "",
        { ValueKind: JsonValueKind.Array } v when v.GetArrayLength() > 0 => DefaultText(v[0]),
        { ValueKind: JsonValueKind.True } => "true",
        { ValueKind: JsonValueKind.False } => "false",
        { } v => v.GetRawText()
    };
}
