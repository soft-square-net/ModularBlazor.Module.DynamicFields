using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// A field version's migration spec (<see cref="FieldMigrationSpec"/>) applied to stored values: pure and deterministic
/// (the same spec and values always give the same bytes and report; keys keep their order, a moved or new key goes
/// last). Nothing is ever lost silently: an operation that cannot run leaves the value as it was and says why in the
/// report's warnings. A value the node does not have is not an error: the operation does nothing for it.
/// <para>Content calls <see cref="ApplyTree"/> per post, with the steps of each field it stores; DynamicFields' dry run
/// calls <see cref="ApplyNode"/> on samples.</para>
/// </summary>
public static class FieldMigration
{
    /// <summary>The spec applied to one node's values (content, and style when given); <c>wrap</c> does nothing here.</summary>
    public static FieldMigrationResult Apply(FieldMigrationSpec spec, JsonElement content, JsonElement? style = null)
    {
        ArgumentNullException.ThrowIfNull(spec);
        var run = new Run("");
        var (newContent, newStyle) = run.Values(spec, content, style ?? default);
        return new FieldMigrationResult(newContent, newStyle, run.Report());
    }

    /// <summary>The spec applied to a node's content given as JSON text: the new JSON text and the report.</summary>
    public static (string Values, MigrationReport Report) Apply(FieldMigrationSpec spec, string valuesJson)
    {
        using var document = JsonDocument.Parse(valuesJson);
        var result = Apply(spec, document.RootElement);
        return (result.Report.Changed ? result.Content.GetRawText() : valuesJson, result.Report);
    }

    /// <summary>
    /// The spec applied to one node made with <see cref="FieldMigrationSpec.FromVersion"/>: its values, its children
    /// (<c>wrap</c>), and its version, which becomes <paramref name="toVersion"/>. <paramref name="takenNodeIds"/>: the
    /// node ids of the whole tree, so a wrapper's id stays unique (it gets <c>-2</c>, <c>-3</c>… when taken); it is added
    /// to. <paramref name="at"/>: the node's JSON Pointer in its tree, which the report's paths start with.
    /// </summary>
    public static NodeMigrationResult ApplyNode(FieldMigrationSpec spec, int toVersion, ContentNode node, ISet<string>? takenNodeIds = null, string at = "")
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(node);
        var run = new Run(at);
        var (content, style) = run.Values(spec, node.Content, node.Style);
        var children = run.Children(spec, node.Children, takenNodeIds ?? new HashSet<string>(StringComparer.Ordinal));
        return new NodeMigrationResult(node with { FieldVersion = toVersion, Content = content, Style = style, Children = children }, run.Report());
    }

    /// <summary>
    /// Every node of <paramref name="field"/> in the tree moved as far as <paramref name="steps"/> go: a node made with a
    /// step's <see cref="FieldMigrationSpec.FromVersion"/> gets that step's spec and version, then the next step from there,
    /// and so on. A node is never moved without a step, so a version published without a spec stops the chain (pass an
    /// empty spec to move values as they are). Node ids stay unique across the tree.
    /// </summary>
    public static TreeMigrationResult ApplyTree(ContentNode root, string field, IEnumerable<FieldMigrationStep> steps)
    {
        ArgumentNullException.ThrowIfNull(root);
        var byFrom = new Dictionary<int, FieldMigrationStep>();
        foreach (var step in steps.Where(s => s.Spec is not null && s.Version > s.Spec.FromVersion).OrderBy(s => s.Version))
            byFrom.TryAdd(step.Spec.FromVersion, step);

        var taken = new HashSet<string>(StringComparer.Ordinal);
        Collect(root, taken);
        List<MigrationChange> changes = [];
        List<ContentIssue> warnings = [];
        var migrated = 0;

        ContentNode Walk(ContentNode node, string at)
        {
            var moved = false;
            for (var guard = 0; guard <= byFrom.Count && node.Field == field && byFrom.TryGetValue(node.FieldVersion, out var step); guard++)
            {
                var result = ApplyNode(step.Spec, step.Version, node, taken, at);
                changes.AddRange(result.Report.Changes);
                warnings.AddRange(result.Report.Warnings);
                node = result.Node;
                moved = true;
            }
            if (moved) migrated++;
            if (node.Children is not { Count: > 0 } children) return node;
            var next = new List<ContentNode>(children.Count);
            for (var i = 0; i < children.Count; i++) next.Add(children[i] is null ? children[i] : Walk(children[i], $"{at}/children/{i}"));
            return node with { Children = next };
        }

        var migratedRoot = Walk(root, "");
        return new TreeMigrationResult(migrated == 0 ? root : migratedRoot, new MigrationReport(changes.Count > 0, changes, warnings), migrated);
    }

    /// <summary>
    /// Where a top-level content key ends up after the spec (rename and move of top-level keys), or null when its value
    /// is dropped, split or moved under another object: for what is kept beside the values by key, such as translations.
    /// </summary>
    public static string? MigratedKey(FieldMigrationSpec spec, string key)
    {
        string? current = key;
        foreach (var op in spec.Ops)
        {
            if (current is null) break;
            if (op is null || op.Scope is { } scope && scope != MigrationScopes.Content || op.From != current) continue;
            current = op.Op switch
            {
                MigrationOps.Rename or MigrationOps.Move => op.To is { } to && !to.Contains('/') ? to : null,
                MigrationOps.Drop or MigrationOps.Split => null,
                _ => current
            };
        }
        return current;
    }

    /// <summary>Whether a path is keys joined by <c>/</c>, none of them empty.</summary>
    public static bool IsPath(string? path) => path is { Length: > 0 } && path.Split('/').All(s => s.Length > 0 && s.Trim() == s);

    private static void Collect(ContentNode node, HashSet<string> ids)
    {
        if (node.NodeId is { } id) ids.Add(id);
        foreach (var child in node.Children ?? []) if (child is not null) Collect(child, ids);
    }

    /// <summary>One application: the changes and warnings, in order.</summary>
    private sealed class Run(string at)
    {
        private readonly List<MigrationChange> _changes = [];
        private readonly List<ContentIssue> _warnings = [];

        public MigrationReport Report() => _changes.Count == 0 && _warnings.Count == 0 ? MigrationReport.None : new(_changes.Count > 0, _changes, _warnings);

        public (JsonElement Content, JsonElement Style) Values(FieldMigrationSpec spec, JsonElement content, JsonElement style)
        {
            var contentNode = Open(content, MigrationScopes.Content);
            var styleNode = Open(style, MigrationScopes.Style);
            var (contentChanged, styleChanged) = (false, false);
            for (var i = 0; i < spec.Ops.Count; i++)
            {
                var op = spec.Ops[i];
                if (op is null || op.Op == MigrationOps.Wrap) continue;
                var scope = op.Scope ?? MigrationScopes.Content;
                var target = scope == MigrationScopes.Style ? styleNode : contentNode;
                if (target is null) continue;
                var before = _changes.Count;
                Op(i, op, target, scope);
                if (_changes.Count == before) continue;
                if (scope == MigrationScopes.Style) styleChanged = true; else contentChanged = true;
            }
            return (contentChanged ? JsonSerializer.SerializeToElement(contentNode) : content,
                styleChanged ? JsonSerializer.SerializeToElement(styleNode) : style);
        }

        public IReadOnlyList<ContentNode>? Children(FieldMigrationSpec spec, IReadOnlyList<ContentNode>? children, ISet<string> taken)
        {
            var list = children;
            for (var i = 0; i < spec.Ops.Count; i++)
            {
                var op = spec.Ops[i];
                if (op is not { Op: MigrationOps.Wrap, Field: { Length: > 0 } wrapper, Version: { } version }) continue;
                var current = list ?? [];
                if (current.Any(c => c?.Field == wrapper)) continue;
                var wraps = new Func<ContentNode?, bool>(c => c is not null && (op.Fields is not { } fields || fields.Contains(c.Field)));
                var first = current.Select((c, index) => (c, index)).FirstOrDefault(x => wraps(x.c)).index;
                var inside = current.Where(wraps).Cast<ContentNode>().ToList();
                var position = inside.Count == 0 ? 0 : first;
                var id = op.NodeId is { Length: > 0 } wanted ? Free(wanted, taken) : null;
                var node = new ContentNode(wrapper, version, Empty(), Empty(), inside, id);
                var next = current.Where(c => !wraps(c)).ToList();
                next.Insert(position, node);
                var j = 0;
                for (var k = 0; k < current.Count; k++)
                    if (wraps(current[k])) _changes.Add(new(i, MigrationOps.Wrap, $"{at}/children/{k}", $"{at}/children/{position}/children/{j++}"));
                if (inside.Count == 0) _changes.Add(new(i, MigrationOps.Wrap, $"{at}/children/{position}"));
                list = next;
            }
            return list;
        }

        private JsonObject? Open(JsonElement value, string scope)
        {
            if (value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null) return [];
            if (value.ValueKind == JsonValueKind.Object) return JsonNode.Parse(value.GetRawText()) as JsonObject;
            // Only a scope an op names gets a warning; a broken value is the validator's to report.
            return null;
        }

        private void Op(int i, MigrationOp op, JsonObject root, string scope)
        {
            switch (op.Op)
            {
                case MigrationOps.Rename: Move(i, op, root, scope, inPlace: true); break;
                case MigrationOps.Move: Move(i, op, root, scope, inPlace: false); break;
                case MigrationOps.SetDefault: SetDefault(i, op, root, scope); break;
                case MigrationOps.Drop: Drop(i, op, root, scope); break;
                case MigrationOps.Split: Split(i, op, root, scope); break;
                case MigrationOps.Convert: Convert(i, op, root, scope); break;
            }
        }

        private string Pointer(string scope, string path) => $"{at}/{scope}/{string.Join('/', path.Split('/').Select(s => s.Replace("~", "~0")))}";

        private void Move(int i, MigrationOp op, JsonObject root, string scope, bool inPlace)
        {
            if (!IsPath(op.From) || !IsPath(op.To) || op.From == op.To) return;
            if (!TryGet(root, op.From!, out var parent, out var key)) return;
            if (TryGet(root, op.To!, out _, out _, nullIsMissing: true))
            {
                Warn(MigrationWarnings.TargetTaken, MigrationWarnings.TargetTakenText, Pointer(scope, op.To!), ("from", op.From!));
                return;
            }
            var toSegments = op.To!.Split('/');
            if (inPlace && Parent(op.From!) == Parent(op.To!))
            {
                // A null at the new key is no value: it gives way.
                if (parent!.ContainsKey(toSegments[^1])) parent.Remove(toSegments[^1]);
                var value = parent[key!];
                var index = parent.IndexOf(key!);
                parent.Remove(key!);
                parent.Insert(index, toSegments[^1], value);
            }
            else
            {
                if (!CanCreate(root, toSegments, scope)) return;
                var value = parent![key!];
                parent.Remove(key!);
                var target = Container(root, toSegments, create: true, scope)!;
                if (target.ContainsKey(toSegments[^1])) target.Remove(toSegments[^1]);
                target[toSegments[^1]] = value;
            }
            _changes.Add(new(i, op.Op, Pointer(scope, op.From!), Pointer(scope, op.To!)));
        }

        private void SetDefault(int i, MigrationOp op, JsonObject root, string scope)
        {
            if (!IsPath(op.To) || op.Value is not { } value || value.ValueKind == JsonValueKind.Undefined) return;
            if (TryGet(root, op.To!, out _, out _, nullIsMissing: true)) return;
            var segments = op.To!.Split('/');
            if (!CanCreate(root, segments, scope)) return;
            var target = Container(root, segments, create: true, scope)!;
            if (target.ContainsKey(segments[^1])) target.Remove(segments[^1]);
            target[segments[^1]] = JsonNode.Parse(value.GetRawText());
            _changes.Add(new(i, op.Op, Pointer(scope, op.To!)));
        }

        private void Drop(int i, MigrationOp op, JsonObject root, string scope)
        {
            if (!IsPath(op.From) || !TryGet(root, op.From!, out var parent, out var key)) return;
            parent!.Remove(key!);
            _changes.Add(new(i, op.Op, Pointer(scope, op.From!)));
        }

        private void Split(int i, MigrationOp op, JsonObject root, string scope)
        {
            if (!IsPath(op.From) || op.Into is not { Count: > 0 } into || into.Any(p => p is null || !IsPath(p.To))) return;
            if (!TryGet(root, op.From!, out var parent, out var key, nullIsMissing: true)) return;
            var value = parent![key!]!;
            var from = Pointer(scope, op.From!);

            var parts = new JsonNode?[into.Count];
            switch (value)
            {
                case JsonValue text when text.TryGetValue<string>(out var s) && op.Separator is { Length: > 0 } separator:
                    var pieces = s.Split(separator);
                    for (var p = 0; p < into.Count && p < pieces.Length; p++)
                    {
                        var piece = (p == into.Count - 1 ? string.Join(separator, pieces[p..]) : pieces[p]).Trim();
                        parts[p] = piece.Length == 0 ? null : JsonValue.Create(piece);
                    }
                    break;
                case JsonArray list:
                    for (var p = 0; p < into.Count && p < list.Count; p++) parts[p] = list[p]?.DeepClone();
                    if (list.Count > into.Count)
                        Warn(MigrationWarnings.SplitExtra, MigrationWarnings.SplitExtraText, from,
                            ("count", list.Count.ToString(CultureInfo.InvariantCulture)), ("targets", into.Count.ToString(CultureInfo.InvariantCulture)));
                    break;
                case JsonObject obj when into.All(p => p.From is { Length: > 0 }):
                    for (var p = 0; p < into.Count; p++) parts[p] = obj.TryGetPropertyValue(into[p].From!, out var part) ? part?.DeepClone() : null;
                    break;
                default:
                    Warn(MigrationWarnings.NotSplittable, MigrationWarnings.NotSplittableText, from);
                    return;
            }

            // Every target must be free (the source itself is), or nothing moves.
            for (var p = 0; p < into.Count; p++)
            {
                if (parts[p] is null || into[p].To == op.From) continue;
                if (TryGet(root, into[p].To, out _, out _, nullIsMissing: true))
                {
                    Warn(MigrationWarnings.TargetTaken, MigrationWarnings.TargetTakenText, Pointer(scope, into[p].To), ("from", op.From!));
                    return;
                }
                if (!CanCreate(root, into[p].To.Split('/'), scope)) return;
            }

            parent.Remove(key!);
            _changes.Add(new(i, op.Op, from));
            for (var p = 0; p < into.Count; p++)
            {
                if (parts[p] is not { } part) continue;
                var segments = into[p].To.Split('/');
                var target = Container(root, segments, create: true, scope)!;
                if (target.ContainsKey(segments[^1])) target.Remove(segments[^1]);
                target[segments[^1]] = part;
                _changes.Add(new(i, op.Op, from, Pointer(scope, into[p].To)));
            }
        }

        private void Convert(int i, MigrationOp op, JsonObject root, string scope)
        {
            if (!IsPath(op.From) || op.Kind is not { } kind || !MigrationKinds.All.Contains(kind)) return;
            if (!TryGet(root, op.From!, out var parent, out var key, nullIsMissing: true)) return;
            var value = parent![key!]!;
            var at = Pointer(scope, op.From!);
            JsonNode? next;
            var remove = false;
            switch (kind)
            {
                case MigrationKinds.List:
                    if (value is JsonArray) return;
                    next = new JsonArray(value.DeepClone());
                    break;
                case MigrationKinds.Single:
                    if (value is not JsonArray list) return;
                    if (list.Count > 1)
                        Warn(MigrationWarnings.ListCut, MigrationWarnings.ListCutText, at, ("count", list.Count.ToString(CultureInfo.InvariantCulture)));
                    next = list.Count == 0 ? null : list[0]?.DeepClone();
                    remove = list.Count == 0;
                    break;
                default:
                    if (value is JsonArray items)
                    {
                        var converted = new JsonArray();
                        var same = true;
                        foreach (var item in items)
                        {
                            if (Scalar(item, kind) is not { } c) { NotConvertible(at, kind); return; }
                            same &= c.ToJsonString() == item?.ToJsonString();
                            converted.Add(c);
                        }
                        if (same) return;
                        next = converted;
                    }
                    else
                    {
                        if (Scalar(value, kind) is not { } c) { NotConvertible(at, kind); return; }
                        if (c.ToJsonString() == value.ToJsonString()) return;
                        next = c;
                    }
                    break;
            }
            if (remove) parent.Remove(key!);
            else parent[key!] = next;
            _changes.Add(new(i, op.Op, at));
        }

        private void NotConvertible(string at, string kind) =>
            Warn(MigrationWarnings.NotConvertible, MigrationWarnings.NotConvertibleText, at, ("kind", kind));

        private static JsonNode? Scalar(JsonNode? value, string kind)
        {
            if (value is not JsonValue v) return null;
            var element = JsonSerializer.SerializeToElement(v);
            switch (kind)
            {
                case MigrationKinds.Text:
                    return element.ValueKind switch
                    {
                        JsonValueKind.String => JsonValue.Create(element.GetString()),
                        JsonValueKind.Number => JsonValue.Create(element.GetRawText()),
                        JsonValueKind.True => JsonValue.Create("true"),
                        JsonValueKind.False => JsonValue.Create("false"),
                        _ => null
                    };
                case MigrationKinds.Integer:
                    if (element.ValueKind == JsonValueKind.Number)
                        return element.TryGetInt64(out var whole) ? JsonValue.Create(whole)
                            : element.TryGetDecimal(out var d) && d == decimal.Truncate(d) && d is >= long.MinValue and <= long.MaxValue ? JsonValue.Create((long)d) : null;
                    return element.ValueKind == JsonValueKind.String
                           && long.TryParse(element.GetString()!.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed)
                        ? JsonValue.Create(parsed) : null;
                case MigrationKinds.Decimal:
                    if (element.ValueKind == JsonValueKind.Number) return JsonNode.Parse(element.GetRawText());
                    return element.ValueKind == JsonValueKind.String
                           && decimal.TryParse(element.GetString()!.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                        ? JsonValue.Create(number) : null;
                case MigrationKinds.Boolean:
                    return element.ValueKind switch
                    {
                        JsonValueKind.True or JsonValueKind.False => JsonValue.Create(element.GetBoolean()),
                        JsonValueKind.String when bool.TryParse(element.GetString()!.Trim(), out var b) => JsonValue.Create(b),
                        JsonValueKind.Number when element.GetRawText() is "1" or "0" => JsonValue.Create(element.GetRawText() == "1"),
                        _ => null
                    };
                default:
                    return null;
            }
        }

        private void Warn(string code, string text, string path, params (string, string)[] args) =>
            _warnings.Add(MigrationWarnings.At(code, text, path, [("path", path), .. args]));

        /// <summary>The value at a path: its parent object and key; false when the path has no value (or null, when asked).</summary>
        private static bool TryGet(JsonObject root, string path, out JsonObject? parent, out string? key, bool nullIsMissing = false)
        {
            var segments = path.Split('/');
            JsonObject current = root;
            (parent, key) = (null, null);
            for (var s = 0; s < segments.Length - 1; s++)
            {
                if (!current.TryGetPropertyValue(segments[s], out var next) || next is not JsonObject obj) return false;
                current = obj;
            }
            if (!current.TryGetPropertyValue(segments[^1], out var value)) return false;
            if (nullIsMissing && value is null) return false;
            (parent, key) = (current, segments[^1]);
            return true;
        }

        /// <summary>Whether the objects a path needs exist or can be made: a value in the way (not an object) is a warning.</summary>
        private bool CanCreate(JsonObject root, string[] segments, string scope)
        {
            JsonObject current = root;
            for (var s = 0; s < segments.Length - 1; s++)
            {
                if (!current.TryGetPropertyValue(segments[s], out var next) || next is null) return true;
                if (next is not JsonObject obj)
                {
                    Warn(MigrationWarnings.NotObject, MigrationWarnings.NotObjectText, Pointer(scope, string.Join('/', segments[..(s + 1)])));
                    return false;
                }
                current = obj;
            }
            return true;
        }

        /// <summary>The object a path's last key goes in, made on the way when <paramref name="create"/>.</summary>
        private static JsonObject? Container(JsonObject root, string[] segments, bool create, string scope)
        {
            JsonObject current = root;
            for (var s = 0; s < segments.Length - 1; s++)
            {
                if (current.TryGetPropertyValue(segments[s], out var next) && next is JsonObject obj) { current = obj; continue; }
                if (!create || next is not null && next is not JsonObject) return null;
                var made = new JsonObject();
                if (current.ContainsKey(segments[s])) current.Remove(segments[s]);
                current[segments[s]] = made;
                current = made;
            }
            return current;
        }

        private static string Parent(string path) => path.LastIndexOf('/') is var slash and >= 0 ? path[..slash] : "";

        private static string Free(string wanted, ISet<string> taken)
        {
            var id = wanted;
            for (var n = 2; !taken.Add(id); n++) id = $"{wanted}-{n}";
            return id;
        }

        private static JsonElement Empty() => JsonSerializer.SerializeToElement(new JsonObject());
    }
}

/// <summary>A field version (<see cref="Version"/>) and the spec it was published with: one step of <see cref="FieldMigration.ApplyTree"/>.</summary>
public readonly record struct FieldMigrationStep(int Version, FieldMigrationSpec Spec);

/// <summary>What <see cref="FieldMigration.Apply(FieldMigrationSpec, JsonElement, JsonElement?)"/> gives: the new values and the report.</summary>
public sealed class FieldMigrationResult(JsonElement content, JsonElement style, MigrationReport report)
{
    public JsonElement Content { get; } = content;
    public JsonElement Style { get; } = style;
    public MigrationReport Report { get; } = report;
}

/// <summary>What <see cref="FieldMigration.ApplyNode"/> gives: the node at its new version, and the report.</summary>
public sealed class NodeMigrationResult(ContentNode node, MigrationReport report)
{
    public ContentNode Node { get; } = node;
    public MigrationReport Report { get; } = report;
}

/// <summary>
/// What <see cref="FieldMigration.ApplyTree"/> gives: the tree (the same instance when no node moved), the report of all
/// its nodes (paths from the root), and how many nodes moved to a newer version (<see cref="Nodes"/>; a post with any
/// is a changed post, even when <see cref="MigrationReport.Changed"/> is false: its version changed).
/// </summary>
public sealed class TreeMigrationResult(ContentNode root, MigrationReport report, int nodes)
{
    public ContentNode Root { get; } = root;
    public MigrationReport Report { get; } = report;
    public int Nodes { get; } = nodes;
}
