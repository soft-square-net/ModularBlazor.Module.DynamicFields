using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

/// <summary>
/// What a field version is, for checking a migration spec: its values, its style keys and the fields it can contain.
/// </summary>
public sealed record FieldShape(int? Version, IReadOnlyList<FieldProperty> Properties, IReadOnlyList<StyleProperty> Style, IReadOnlyList<string> Children)
{
    public static FieldShape Of(FieldSnapshot s) => new(s.Version, s.Properties, s.Style, [.. s.Children.Select(c => c.FieldKey)]);

    /// <summary>A draft, as the version it would be published as (<paramref name="version"/>; null: not known).</summary>
    public static FieldShape Of(FieldDraft d, int? version = null) => new(version, d.Properties, d.Style, [.. d.Children.Select(c => c.FieldKey)]);
}

/// <summary>
/// The rules of a field-version migration spec (<see cref="FieldMigrationSpec"/>, proposal #22). <see cref="CheckShape"/>
/// runs when a draft is saved: the spec is well formed. <see cref="Check"/> runs against the two versions, on publish and
/// for <c>POST /fields/{key}/migration/check</c>: every value it reads is there at that step, every value it writes is
/// one of the new version's and is written once, nothing of the old version is left that the new one would refuse, and
/// a value the new version requires is always filled (an error when nothing fills it, a warning when it comes from an
/// optional value with no default after it).
/// </summary>
public static class FieldMigrationRules
{
    /// <summary>The most operations in one spec.</summary>
    public const int MaxOps = 100;

    /// <summary>The spec as stored (null stays null), or a <see cref="DomainException"/> when it is not well formed.</summary>
    public static FieldMigrationSpec? CheckShape(FieldMigrationSpec? spec)
    {
        if (spec is null) return null;
        if (spec.FromVersion < 1) throw new DomainException("A migration starts from a published version (fromVersion 1 or more).");
        var ops = spec.Ops ?? [];
        if (ops.Count > MaxOps) throw new DomainException($"A migration has at most {MaxOps} operations.");
        for (var i = 0; i < ops.Count; i++)
        {
            if (ops[i] is not { } op) throw new DomainException($"Migration operation {i} is empty.");
            if (!MigrationOps.All.Contains(op.Op))
                throw new DomainException($"Migration operation {i}: '{op.Op}' is not one of {string.Join(", ", MigrationOps.All)}.");
            if (op.Scope is { } scope && scope is not (MigrationScopes.Content or MigrationScopes.Style))
                throw new DomainException($"Migration operation {i}: the scope is content or style, not '{scope}'.");
        }
        return spec with { Ops = [.. ops] };
    }

    /// <summary>
    /// The spec checked against the version it starts from (<paramref name="from"/>) and the one it leads to
    /// (<paramref name="to"/>): errors in <see cref="ContentReport.Issues"/>, at JSON Pointers into the spec
    /// (<c>/ops/2/to</c>), advice in its warnings.
    /// </summary>
    public static ContentReport Check(FieldMigrationSpec spec, FieldShape from, FieldShape to)
    {
        List<ContentIssue> issues = [];
        List<ContentIssue> warnings = [];
        if (from.Version is { } expected && spec.FromVersion != expected)
            issues.Add(IssueCodes.MigrationFromVersion.At("/fromVersion", ("from", spec.FromVersion), ("expected", expected)));

        var newValues = to.Properties.ToDictionary(p => p.Key, StringComparer.Ordinal);
        var newStyle = to.Style.Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var content = new Scope(MigrationScopes.Content, from.Properties.ToDictionary(p => p.Key, p => new Source(FieldLogic.IsAlwaysRequired(p), p.Key), StringComparer.Ordinal),
            k => newValues.ContainsKey(k));
        var style = new Scope(MigrationScopes.Style, from.Style.ToDictionary(s => s.Key, s => new Source(false, s.Key), StringComparer.Ordinal),
            newStyle.Contains);

        var ops = spec.Ops ?? [];
        for (var i = 0; i < ops.Count; i++)
        {
            var op = ops[i];
            var at = $"/ops/{i}";
            if (op is null || !MigrationOps.All.Contains(op.Op))
            {
                issues.Add(IssueCodes.MigrationOpUnknown.At($"{at}/op", ("op", op?.Op), ("ops", MigrationOps.All)));
                continue;
            }
            if (op.Op == MigrationOps.Wrap)
            {
                Wrap(op, at, from, to, issues);
                continue;
            }
            if (op.Scope is { } scopeName && scopeName is not (MigrationScopes.Content or MigrationScopes.Style))
            {
                issues.Add(IssueCodes.MigrationScopeInvalid.At($"{at}/scope", ("scope", scopeName)));
                continue;
            }
            var scope = op.Scope == MigrationScopes.Style ? style : content;
            var version = from.Version?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?";

            bool Needs(string? value, string member)
            {
                if (value is null) { issues.Add(IssueCodes.MigrationNeeds.At($"{at}/{member}", ("op", op.Op), ("member", member))); return false; }
                if (!FieldMigration.IsPath(value)) { issues.Add(IssueCodes.MigrationPathInvalid.At($"{at}/{member}", ("path", value))); return false; }
                return true;
            }

            // The value read: there at this step (in the old version, or put there by an earlier operation).
            Source? Read()
            {
                var top = Top(op.From!);
                if (scope.Values.TryGetValue(top, out var source)) return source;
                issues.Add(IssueCodes.MigrationNoValue.At($"{at}/from", ("key", top), ("version", version)));
                return null;
            }

            // A value written: one of the new version's, written once, and not over a value still there.
            bool Write(string path, string member, int index, bool overExisting)
            {
                var top = Top(path);
                var ok = true;
                if (!scope.InNew(top)) { issues.Add(IssueCodes.MigrationNotInNew.At($"{at}/{member}", ("key", top))); ok = false; }
                if (scope.Written.TryGetValue(path, out var other))
                {
                    issues.Add(IssueCodes.MigrationTargetTwice.At($"{at}/{member}", ("path", path), ("other", other)));
                    ok = false;
                }
                else if (!overExisting && !path.Contains('/') && scope.Values.ContainsKey(top))
                {
                    issues.Add(IssueCodes.MigrationTargetKept.At($"{at}/{member}", ("key", top)));
                    ok = false;
                }
                scope.Written.TryAdd(path, index);
                return ok;
            }

            switch (op.Op)
            {
                case MigrationOps.Rename or MigrationOps.Move:
                {
                    if (!(Needs(op.From, "from") & Needs(op.To, "to"))) break;
                    if (op.From == op.To) { issues.Add(IssueCodes.MigrationSamePath.At($"{at}/to", ("path", op.To))); break; }
                    if (op.Op == MigrationOps.Rename && Parent(op.From!) != Parent(op.To!))
                    {
                        issues.Add(IssueCodes.MigrationRenameParent.At($"{at}/to", ("from", op.From), ("to", op.To)));
                        break;
                    }
                    if (Read() is not { } source) break;
                    var whole = !op.From!.Contains('/');
                    if (whole) scope.Values.Remove(Top(op.From));
                    if (!Write(op.To!, "to", i, overExisting: false)) break;
                    scope.Put(op.To!, whole ? source : new Source(false, op.From));
                    break;
                }
                case MigrationOps.SetDefault:
                {
                    if (!Needs(op.To, "to")) break;
                    if (op.Value is not { ValueKind: not JsonValueKind.Undefined } value)
                    {
                        issues.Add(IssueCodes.MigrationNeeds.At($"{at}/value", ("op", op.Op), ("member", "value")));
                        break;
                    }
                    var top = Top(op.To!);
                    if (!scope.InNew(top)) { issues.Add(IssueCodes.MigrationNotInNew.At($"{at}/to", ("key", top))); break; }
                    if (scope.Name == MigrationScopes.Content && !op.To!.Contains('/') && newValues[top] is var property
                        && !Fits(property, value, out var kind))
                        issues.Add(IssueCodes.MigrationDefaultKind.At($"{at}/value", ("label", property.Label), ("kind", kind)));
                    scope.Put(op.To!, new Source(true, top));
                    break;
                }
                case MigrationOps.Drop:
                {
                    if (!Needs(op.From, "from") || Read() is null) break;
                    if (!op.From!.Contains('/')) scope.Values.Remove(op.From);
                    break;
                }
                case MigrationOps.Split:
                {
                    if (!Needs(op.From, "from")) break;
                    if (op.Into is not { Count: > 0 } into)
                    {
                        issues.Add(IssueCodes.MigrationNeeds.At($"{at}/into", ("op", op.Op), ("member", "into")));
                        break;
                    }
                    if (Read() is null) break;
                    if (!op.From!.Contains('/')) scope.Values.Remove(op.From);
                    for (var p = 0; p < into.Count; p++)
                    {
                        if (into[p]?.To is not { } target) { issues.Add(IssueCodes.MigrationNeeds.At($"{at}/into/{p}/to", ("op", op.Op), ("member", "to"))); continue; }
                        if (!FieldMigration.IsPath(target)) { issues.Add(IssueCodes.MigrationPathInvalid.At($"{at}/into/{p}/to", ("path", target))); continue; }
                        if (Write(target, $"into/{p}/to", i, overExisting: target == op.From)) scope.Put(target, new Source(false, op.From));
                    }
                    break;
                }
                case MigrationOps.Convert:
                {
                    if (!Needs(op.From, "from")) break;
                    if (op.Kind is not { } kind || !MigrationKinds.All.Contains(kind))
                    {
                        issues.Add(IssueCodes.MigrationKindUnknown.At($"{at}/kind", ("kind", op.Kind), ("kinds", MigrationKinds.All)));
                        break;
                    }
                    Read();
                    break;
                }
            }
        }

        // What is left: nothing the new version would refuse, and every value it requires.
        foreach (var scope in new[] { content, style })
            foreach (var key in scope.Values.Keys.Where(k => !scope.InNew(k)).Order(StringComparer.Ordinal))
                issues.Add(IssueCodes.MigrationLeftOver.At("/ops", ("key", scope.Name == MigrationScopes.Style ? $"style/{key}" : key)));
        foreach (var property in to.Properties.Where(FieldLogic.IsAlwaysRequired))
        {
            if (!content.Values.TryGetValue(property.Key, out var source))
                issues.Add(IssueCodes.MigrationNeedsDefault.At("/ops", ("label", property.Label)));
            else if (!source.Always)
                warnings.Add(IssueCodes.MigrationMayBeMissing.At("/ops", ("label", property.Label), ("key", source.Origin)));
        }
        return ContentReport.Of(issues, warnings);
    }

    private static void Wrap(MigrationOp op, string at, FieldShape from, FieldShape to, List<ContentIssue> issues)
    {
        if (op.Field is not { Length: > 0 } field) { issues.Add(IssueCodes.MigrationNeeds.At($"{at}/field", ("op", op.Op), ("member", "field"))); return; }
        if (op.Version is not >= 1) issues.Add(IssueCodes.MigrationNeeds.At($"{at}/version", ("op", op.Op), ("member", "version")));
        if (!to.Children.Contains(field)) issues.Add(IssueCodes.MigrationChildNew.At($"{at}/field", ("field", field)));
        var fields = op.Fields ?? [];
        for (var f = 0; f < fields.Count; f++)
            if (!from.Children.Contains(fields[f]))
                issues.Add(IssueCodes.MigrationChildOld.At($"{at}/fields/{f}", ("version", from.Version), ("field", fields[f])));
    }

    /// <summary>Whether a default is a value of the property's kind (by its JSON type); <paramref name="kind"/> names it.</summary>
    private static bool Fits(FieldProperty property, JsonElement value, out string kind)
    {
        if (property.Multiple) { kind = "list"; return value.ValueKind == JsonValueKind.Array; }
        (kind, var type) = property.Kind switch
        {
            PropertyKind.Integer or PropertyKind.Decimal => ("number", JsonValueKind.Number),
            PropertyKind.Boolean => ("yes/no", JsonValueKind.True),
            PropertyKind.Lookup or PropertyKind.Reference => ("object", JsonValueKind.Object),
            _ => ("text", JsonValueKind.String)
        };
        return type == JsonValueKind.True ? value.ValueKind is JsonValueKind.True or JsonValueKind.False
            : type == JsonValueKind.Number && property.Kind == PropertyKind.Integer
                ? value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _)
                : value.ValueKind == type;
    }

    private static string Top(string path) => path.Split('/')[0];

    private static string Parent(string path) => path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";

    /// <summary>Where a value at this step comes from: <see cref="Always"/> when every post has it.</summary>
    private sealed record Source(bool Always, string Origin);

    /// <summary>The top-level values of content (or style) at the current step, and the paths written so far.</summary>
    private sealed class Scope(string name, Dictionary<string, Source> values, Func<string, bool> inNew)
    {
        public string Name { get; } = name;
        public Dictionary<string, Source> Values { get; } = values;
        public Dictionary<string, int> Written { get; } = new(StringComparer.Ordinal);
        public bool InNew(string key) => inNew(key);

        /// <summary>A value now at <paramref name="path"/>: a top-level key takes the source; a nested one keeps its object.</summary>
        public void Put(string path, Source source)
        {
            var top = Top(path);
            if (!path.Contains('/')) Values[top] = Values.TryGetValue(top, out var was) && was.Always ? was : source;
            else if (!Values.ContainsKey(top)) Values[top] = source with { Always = false };
        }
    }
}
