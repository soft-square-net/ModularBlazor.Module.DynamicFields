using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.Translation;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// The schema engine: checks content with the field versions' compiled schemas (<see cref="FieldSchemaCompiler"/>), in
/// the DynamicFields dialect, with JsonSchema.Net. It walks the tree and checks every node against its own version's
/// schema (<see cref="ChildSchemas.Shallow"/>: the parent's schema checks only which children it allows, at which
/// version and how many), so a node at another version than its parent pins is still checked against the version it
/// names, as Content stores it. The tree keywords of the dialect's <c>reference</c> vocabulary (<c>maxDepth</c>,
/// <c>maxNodes</c>, <c>uniqueNodeIds</c>, read from the root's schema) are applied by the walk; reference existence stays
/// with the owners (LookupReferences), after either engine.
/// <para>
/// The library's errors are mapped back to the issues the legacy rules (<see cref="ContentTreeValidator"/>) report: the
/// same paths and the same messages, written from the field (its labels, options, limits), so consumers see no change.
/// What is accepted matches too: string keywords read as the legacy rules read values (<see cref="ContentKeywords"/>),
/// and the instance is prepared as they read it (<see cref="Check.Instance"/>). The one difference: an id or lookup key
/// padded with white space past 128 characters is refused (the legacy rules measured it trimmed).
/// Instance registries only (a dialect registry per engine, a schema registry per compiled version), never the
/// library's global ones: compiled versions of one tenant never meet another's, and nothing outlives the module.
/// </para>
/// <para>
/// Compiled versions are kept across requests in a bounded cache (<see cref="SchemaCache{T}"/>) keyed by tenant, field,
/// version and dialect, when the caller names the tenant; without one, each check compiles what it needs.
/// </para>
/// </summary>
public sealed class SchemaContentValidator : IContentValidator
{
    private static readonly EvaluationOptions Evaluation = new() { OutputFormat = OutputFormat.List, RequireFormatValidation = true };

    /// <summary>The keywords that only apply subschemas: their own errors only summarise their subschemas' errors.</summary>
    private static readonly HashSet<string> Applicators = new(StringComparer.Ordinal)
    {
        "properties", "additionalProperties", "patternProperties", "propertyNames", "items", "prefixItems", "allOf", "anyOf",
        "oneOf", "not", "if", "then", "else", "dependentSchemas", "unevaluatedItems", "unevaluatedProperties", "$ref", "$dynamicRef"
    };

    /// <summary>The cache's default size: compiled versions kept across requests.</summary>
    public const int DefaultCacheSize = 1000;

    private readonly DialectRegistry _dialects = new();
    private readonly SchemaCache<Compiled> _cache;

    public SchemaContentValidator(int cacheSize = DefaultCacheSize)
    {
        _cache = new SchemaCache<Compiled>(cacheSize);
        Vocabulary[] standard =
        [
            Vocabulary.Draft202012_Core, Vocabulary.Draft202012_Applicator, Vocabulary.Draft202012_Unevaluated,
            Vocabulary.Draft202012_Validation, Vocabulary.Draft202012_MetaData, Vocabulary.Draft202012_FormatAnnotation,
            Vocabulary.Draft202012_Content
        ];
        // The dialect's own keywords, as their vocabularies' meta-schemas list them. In this engine they all annotate:
        // what the reference keywords assert is checked by the walk (tree limits) and by the owners (references).
        var own = FieldDialect.Vocabularies.Keys.SelectMany(v =>
            JsonNode.Parse(FieldDialect.Read(v)!)!["properties"]!.AsObject().Select(k => (IKeywordHandler)new DialectKeyword(k.Key)));
        var handlers = ContentKeywords.All // first: each takes the place of the library's keyword of the same name
            .Concat(standard.SelectMany(v => v.Keywords))
            .Append(Json.Schema.Keywords.ThenKeyword.Instance) // JsonSchema.Net 9.4's applicator vocabulary leaves out "then".
            .Concat(own)
            .DistinctBy(h => h.Name, StringComparer.Ordinal);
        _dialects.Register(new Dialect(handlers) { Id = new Uri(FieldDialect.Uri) });
    }

    /// <summary>How many compiled versions the cross-request cache holds.</summary>
    public int CachedSchemas => _cache.Count;

    /// <summary>Whether the cache holds a version compiled for a tenant.</summary>
    public bool IsCached(string tenant, FieldSnapshot field) =>
        _cache.Contains(new SchemaKey(tenant, field.Key, field.Version, FieldDialect.Of(field)));

    public IReadOnlyList<ContentIssue> Validate(ContentNode root, Func<string, int, FieldSnapshot?> resolve, string? tenant = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        var check = new Check(this, resolve, tenant);
        check.Tree(root);
        return check.Issues;
    }

    public IReadOnlyList<ContentIssue> ValidateValues(FieldSnapshot field, JsonElement content, JsonElement style, string? tenant = null)
    {
        ArgumentNullException.ThrowIfNull(field);
        var check = new Check(this, (_, _) => null, tenant);
        check.Values(field, content, style);
        return check.Issues;
    }

    /// <summary>A dialect keyword: valid wherever its meta-schema allows it, kept as an annotation.</summary>
    private sealed class DialectKeyword(string name) : IKeywordHandler
    {
        public string Name => name;
        public object ValidateKeywordValue(JsonElement value) => value.Clone();
        public void BuildSubschemas(KeywordData data, BuildContext context) { }
        public KeywordEvaluation Evaluate(KeywordData data, EvaluationContext context) =>
            new() { Keyword = name, IsValid = true, Annotation = data.RawValue };
    }

    private sealed record Compiled(FieldSnapshot Field, JsonObject Json, JsonSchema Schema);

    /// <summary>A version compiled in its dialect and built, with a schema registry of its own (shallow: no $ref out).</summary>
    private Compiled Build(FieldSnapshot field)
    {
        var json = FieldSchemaCompiler.Compile(field, ChildSchemas.Shallow);
        var build = new BuildOptions { SchemaRegistry = new SchemaRegistry(), DialectRegistry = _dialects };
        var schema = JsonSchema.Build(JsonSerializer.SerializeToElement(json), build, new Uri(FieldDialect.VersionId(field.Key, field.Version)));
        return new Compiled(field, json, schema);
    }

    /// <summary>One check: the versions it uses (from the cache when the tenant is known), and what it found.</summary>
    private sealed class Check(SchemaContentValidator engine, Func<string, int, FieldSnapshot?> resolve, string? tenant)
    {
        private readonly Dictionary<(string, int), Compiled> _compiled = [];
        private readonly HashSet<(string Path, string? Code, string Message)> _seen = [];
        private readonly Dictionary<string, string> _ids = new(StringComparer.Ordinal);
        private int _nodes, _maxDepth = ContentTreeValidator.MaxDepth, _maxNodes = ContentTreeValidator.MaxNodes;
        private bool _uniqueIds = true;

        public List<ContentIssue> Issues { get; } = [];

        private void Add(string path, IssueCode code, params (string Name, object? Value)[] args) => Add(code.At(path, args));

        private void Add(ContentIssue issue)
        {
            if (_seen.Add((issue.Path, issue.Code, issue.Message))) Issues.Add(issue);
        }

        private Compiled Compile(FieldSnapshot field)
        {
            if (_compiled.TryGetValue((field.Key, field.Version), out var compiled)) return compiled;
            compiled = string.IsNullOrEmpty(tenant)
                ? engine.Build(field)
                : engine._cache.GetOrAdd(new SchemaKey(tenant, field.Key, field.Version, FieldDialect.Of(field)), () => engine.Build(field));
            return _compiled[(field.Key, field.Version)] = compiled;
        }

        public void Tree(ContentNode root)
        {
            // The tree's limits are the root schema's reference keywords; a root that is no post field has none, and the
            // dialect's defaults apply.
            if (resolve(root.Field ?? "", root.FieldVersion) is { } field)
            {
                var json = Compile(field).Json;
                _maxDepth = json["maxDepth"]?.GetValue<int>() ?? _maxDepth;
                _maxNodes = json["maxNodes"]?.GetValue<int>() ?? _maxNodes;
                _uniqueIds = json["uniqueNodeIds"]?.GetValue<bool>() ?? _uniqueIds;
            }
            Node(root, "", depth: 1, isRoot: true, fromParent: null);
        }

        public void Values(FieldSnapshot field, JsonElement content, JsonElement style)
        {
            var node = new ContentNode(field.Key, field.Version, content, style);
            var compiled = Compile(field);
            Map(compiled, node, children: null, "", compiled.Schema.Evaluate(Instance(field, node, children: null), Evaluation), []);
            RepeatedStyle(field, style, "/style");
            Withdrawn(field, content, "/content");
        }

        private void Node(ContentNode node, string path, int depth, bool isRoot, List<ContentIssue>? fromParent)
        {
            if (++_nodes > _maxNodes)
            {
                if (_nodes == _maxNodes + 1) Add(path, IssueCodes.TooManyNodes, ("max", _maxNodes));
                return;
            }
            if (depth > _maxDepth)
            {
                Add(path, IssueCodes.TooDeep, ("max", _maxDepth));
                return;
            }

            NodeId(node, path);

            var field = resolve(node.Field ?? "", node.FieldVersion);
            if (field is null)
            {
                Add($"{path}/field", IssueCodes.FieldNotPublished, ("field", node.Field), ("version", node.FieldVersion));
                return;
            }
            var compiled = Compile(field);
            if (isRoot && compiled.Json["canBeRoot"]?.GetValue<bool>() != true)
                Add($"{path}/field", IssueCodes.NotRoot, ("field", field.Key));
            foreach (var issue in fromParent ?? []) Add(issue);

            var children = node.Children ?? [];
            var forChildren = new Dictionary<int, List<ContentIssue>>();
            Map(compiled, node, children, path, compiled.Schema.Evaluate(Instance(field, node, children), Evaluation), forChildren);
            Withdrawn(field, node.Content, $"{path}/content");
            RepeatedStyle(field, node.Style, $"{path}/style");

            for (var i = 0; i < children.Count; i++)
                if (children[i] is { } child)
                    Node(child, $"{path}/children/{i}", depth + 1, isRoot: false, forChildren.GetValueOrDefault(i));
        }

        /// <summary>The reference vocabulary's node id rules: 1 to 128 characters, not the root's overlay key, used once.</summary>
        private void NodeId(ContentNode node, string path)
        {
            if (node.NodeId is not { } id) return;
            var at = $"{path}/nodeId";
            if (id.Trim().Length == 0 || id.Length > ContentTreeValidator.MaxIdLength || id != id.Trim())
                Add(at, IssueCodes.NodeIdInvalid, ("max", ContentTreeValidator.MaxIdLength));
            else if (id == ContentTranslator.RootId)
                Add(at, IssueCodes.NodeIdReserved, ("id", id));
            else if (_uniqueIds && !_ids.TryAdd(id, path))
                Add(_ids[id].Length == 0 ? IssueCodes.NodeIdTwiceRoot.At(at, ("id", id)) : IssueCodes.NodeIdTwice.At(at, ("id", id), ("other", _ids[id])));
        }

        /// <summary>
        /// The node as its schema reads it: field, version, content and style, and each child by its field and version
        /// only (its own values are checked when the walk reaches it). The node id is the walk's. As the legacy rules
        /// read them: a repeated JSON key means its last value; a number value is the .NET decimal it parses to, or,
        /// when it is none (too large, or a fraction for a whole number), no number at all; and a withdrawn file's
        /// placeholder (MD3) is a file id, its shape checked by <see cref="Withdrawn"/>.
        /// </summary>
        private static JsonElement Instance(FieldSnapshot field, ContentNode node, IReadOnlyList<ContentNode?>? children)
        {
            var instance = new JsonObject { ["field"] = node.Field, ["fieldVersion"] = node.FieldVersion };
            if (node.Content.ValueKind != JsonValueKind.Undefined) instance["content"] = Values(field, Copy(node.Content));
            if (node.Style.ValueKind != JsonValueKind.Undefined) instance["style"] = Copy(node.Style);
            if (children is not null)
                instance["children"] = new JsonArray([.. children.Select(c => c is null ? null : (JsonNode)new JsonObject
                {
                    ["field"] = c.Field,
                    ["fieldVersion"] = c.FieldVersion
                })]);
            return JsonSerializer.SerializeToElement(instance);
        }

        /// <summary>The value rebuilt member by member, so a repeated key holds its last value.</summary>
        private static JsonNode? Copy(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    var members = new JsonObject();
                    foreach (var member in value.EnumerateObject()) members[member.Name] = Copy(member.Value);
                    return members;
                case JsonValueKind.Array:
                    return new JsonArray([.. value.EnumerateArray().Select(Copy)]);
                case JsonValueKind.Null:
                    return null;
                default:
                    return JsonValue.Create(value.Clone());
            }
        }

        /// <summary>The content's number and file values, prepared (see <see cref="Instance"/>).</summary>
        private static JsonNode? Values(FieldSnapshot field, JsonNode? content)
        {
            if (content is not JsonObject values) return content;
            foreach (var p in field.Properties.Where(p => p.Kind is PropertyKind.Asset or PropertyKind.Integer or PropertyKind.Decimal))
            {
                if (!values.TryGetPropertyValue(p.Key, out var value) || value is null) continue;
                if (p.Multiple && value is JsonArray items)
                    for (var i = 0; i < items.Count; i++)
                    {
                        if (items[i] is { } item && Prepared(p, item) is { } replaced) items[i] = replaced;
                    }
                else if (Prepared(p, value) is { } replaced) values[p.Key] = replaced;
            }
            return values;
        }

        /// <summary>What stands in for a file or number value; null to keep it as it is.</summary>
        private static JsonNode? Prepared(FieldProperty p, JsonNode value)
        {
            var element = JsonSerializer.SerializeToElement(value);
            if (p.Kind == PropertyKind.Asset) return WithdrawnAssets.Is(element) ? JsonValue.Create("withdrawn") : null;
            if (element.ValueKind != JsonValueKind.Number) return null;
            var whole = p.Kind == PropertyKind.Integer;
            return element.TryGetDecimal(out var number) && (!whole || number == decimal.Truncate(number))
                ? JsonValue.Create(whole ? decimal.Truncate(number) : number)
                : JsonValue.Create("not a number");
        }

        /// <summary>
        /// The legacy rules check every occurrence of a repeated style key, the schema only the last (see
        /// <see cref="Instance"/>): a style that repeats one also gets their style check.
        /// </summary>
        private void RepeatedStyle(FieldSnapshot field, JsonElement style, string path)
        {
            if (!Repeats(style)) return;
            foreach (var issue in ContentTreeValidator.StyleIssues(field, style, path)) Add(issue);
        }

        private static bool Repeats(JsonElement value)
        {
            if (value.ValueKind != JsonValueKind.Object) return false;
            var names = new HashSet<string>(StringComparer.Ordinal);
            return value.EnumerateObject().Any(m => !names.Add(m.Name) || Repeats(m.Value));
        }

        /// <summary>The shape of each withdrawn file's placeholder in a node's content (<see cref="WithdrawnAssets.Check"/>).</summary>
        private void Withdrawn(FieldSnapshot field, JsonElement content, string path)
        {
            var issues = new List<ContentIssue>();
            foreach (var (at, p, value) in WithdrawnAssets.In(field, content, path)) WithdrawnAssets.Check(p, value, at, issues);
            foreach (var issue in issues) Add(issue);
        }

        // ---- the library's errors, as the legacy issues ---------------------------------------------------------------

        private void Map(Compiled compiled, ContentNode node, IReadOnlyList<ContentNode?>? children, string path,
            EvaluationResults results, Dictionary<int, List<ContentIssue>> forChildren)
        {
            if (results.IsValid) return;
            foreach (var unit in Units(results))
            {
                if (unit.Errors is not { Count: > 0 } errors) continue;
                var evaluation = Tokens(unit.EvaluationPath.ToString());
                // A failed "if" only picks the branch, and an item that does not match "contains" is only not counted.
                if (Keywords(evaluation).Any(k => k is "if" or "contains")) continue;
                var at = Tokens(unit.InstanceLocation.ToString());
                foreach (var keyword in errors.Keys)
                    if (!Applicators.Contains(keyword))
                        Issue(compiled.Field, node, children ?? [], path, at, keyword, evaluation, forChildren);
            }
        }

        private static IEnumerable<EvaluationResults> Units(EvaluationResults results)
        {
            yield return results;
            foreach (var detail in results.Details ?? [])
                foreach (var unit in Units(detail))
                    yield return unit;
        }

        /// <summary>The keywords along an evaluation path (property names and array indexes skipped).</summary>
        private static IEnumerable<string> Keywords(string[] evaluation)
        {
            for (var i = 0; i < evaluation.Length; i++)
            {
                yield return evaluation[i];
                if (evaluation[i] is "properties" or "patternProperties" or "dependentSchemas" or "$defs"
                    or "allOf" or "anyOf" or "oneOf" or "prefixItems") i++;
            }
        }

        private void Issue(FieldSnapshot field, ContentNode node, IReadOnlyList<ContentNode?> children, string path,
            string[] at, string keyword, string[] evaluation, Dictionary<int, List<ContentIssue>> forChildren)
        {
            var here = path + Pointer(at);
            switch (at)
            {
                case [] when keyword == "required":
                case ["content"] when keyword == "type":
                    Add($"{path}/content", IssueCodes.ContentNotObject);
                    return;
                case ["content"] when keyword == "required":
                    var content = node.Content;
                    // MD2: an empty caption, alt or credit of a set file inherits Media's text (checked at publish).
                    var inheriting = ContentAssetTexts.Inheriting(field, content);
                    foreach (var p in field.Properties.Where(p => FieldLogic.IsAlwaysRequired(p) && !content.TryGetProperty(p.Key, out _) && !inheriting.Contains(p.Key)))
                        Add($"{path}/content/{Escape(p.Key)}", IssueCodes.Required, ("label", p.Label));
                    return;
                case ["content", ContentAssetTexts.PinsKey, ..]:
                    return; // a published content's pins (MD2), not a value
                case ["content", var slot, ..] when keyword is "pattern" && ContentAssetTexts.Inheriting(field, node.Content).Contains(slot)
                    && At(node.Content, [slot]) is { ValueKind: JsonValueKind.String } empty && empty.GetString()!.Trim().Length == 0:
                    return; // an empty slot inherits Media's text
                case ["content", var key, .. var rest]:
                    if (field.Properties.FirstOrDefault(p => p.Key == key) is not { } property)
                        Add(here, IssueCodes.UnknownValue, ("field", field.Key), ("name", key));
                    else if (rest.Length == 0 && ContentAssetTexts.Inheriting(field, node.Content).Contains(property.Key)
                        && At(node.Content, [key]) is { ValueKind: JsonValueKind.Null })
                        return; // a null caption, alt or credit of a set file inherits Media's text too
                    else ContentValue(property, rest, keyword, here, At(node.Content, at[1..]),
                        At(node.Content, at[1..Math.Min(at.Length, property.Multiple ? 3 : 2)]));
                    return;
                case ["style"]:
                    Add(here, IssueCodes.StyleNotObject);
                    return;
                case ["style", var name, .. var below]:
                    if (field.Style.FirstOrDefault(s => s.Key == name) is not { } style)
                        Add(here, IssueCodes.UnknownStyle, ("field", field.Key), ("name", name));
                    else if (below.Length == 1 && keyword == "")
                        Add(here, IssueCodes.Breakpoints, ("breakpoints", ContentTreeValidator.Breakpoints));
                    else
                        Add(here, style.Responsive ? IssueCodes.StyleTokenResponsive : IssueCodes.StyleToken, ("label", style.Label), ("values", style.Values));
                    return;
                case ["children"] when keyword is "contains" or "minContains" or "maxContains":
                    var index = Array.IndexOf(evaluation, "allOf");
                    if (index < 0 || index + 1 >= evaluation.Length || !int.TryParse(evaluation[index + 1], out var n)) return;
                    var rules = FieldSchemaCompiler.CountedChildren(field);
                    if (n >= rules.Count) return;
                    var rule = rules[n];
                    var count = children.Count(c => c?.Field == rule.FieldKey);
                    if (count < rule.Min) Add($"{path}/children", IssueCodes.TooFewChildren, ("field", field.Key), ("min", rule.Min), ("child", rule.FieldKey), ("count", count));
                    if (count > rule.Max) Add($"{path}/children", IssueCodes.TooManyChildren, ("field", field.Key), ("max", rule.Max), ("child", rule.FieldKey), ("count", count));
                    return;
                case ["children", _] when keyword == "type":
                    Add(here, IssueCodes.ChildMissing);
                    return;
                case ["children", var i, var member] when int.TryParse(i, out var c) && c < children.Count && children[c] is { } child:
                    // Reported when the walk reaches the child, after its own limits, and only if its version is published.
                    if (resolve(child.Field ?? "", child.FieldVersion) is not { } version) return;
                    var issues = forChildren.TryGetValue(c, out var list) ? list : forChildren[c] = [];
                    if (member == "field")
                        issues.Add(IssueCodes.ChildNotAllowed.At(here, ("parent", field.Key), ("field", version.Key)));
                    else if (member == "fieldVersion" && field.Children.FirstOrDefault(r => r.FieldKey == version.Key) is { } pin)
                        issues.Add(IssueCodes.ChildVersion.At(here, ("parent", field.Key), ("parentVersion", field.Version), ("field", version.Key), ("pinned", pin.Version), ("version", version.Version)));
                    return;
            }
        }

        private void ContentValue(FieldProperty p, string[] rest, string keyword, string here, JsonElement? value, JsonElement? item)
        {
            var label = p.Label;
            if (rest.Length == 0 && value is { ValueKind: JsonValueKind.Null })
            {
                if (FieldLogic.IsAlwaysRequired(p)) Add(here, IssueCodes.Required, ("label", label));
                return;
            }
            if (p.Multiple)
            {
                if (rest.Length == 0)
                {
                    Add(keyword switch
                    {
                        "minItems" => IssueCodes.ListEmpty.At(here, ("label", label)),
                        "maxItems" => IssueCodes.TooManyValues.At(here, ("label", label), ("max", p.Lookup?.MaxSelections)),
                        _ => IssueCodes.NotList.At(here, ("label", label))
                    });
                    return;
                }
                rest = rest[1..];
            }
            if (p.Kind is PropertyKind.Lookup or PropertyKind.Reference)
            {
                // A reference is a posts lookup item, { key, text }, with the same shape issues.
                LookupValue(p, rest, keyword, here, item);
                return;
            }
            Add(p.Kind switch
            {
                PropertyKind.Text or PropertyKind.RichText => keyword switch
                {
                    "pattern" => IssueCodes.Required.At(here, ("label", label)),
                    "minLength" => IssueCodes.MinLength.At(here, ("label", label), ("min", p.MinLength)),
                    "maxLength" => IssueCodes.MaxLength.At(here, ("label", label), ("max", p.MaxLength)),
                    _ => IssueCodes.NotText.At(here, ("label", label))
                },
                PropertyKind.Integer or PropertyKind.Decimal => keyword switch
                {
                    "minimum" => IssueCodes.Minimum.At(here, ("label", label), ("min", p.Minimum)),
                    "maximum" => IssueCodes.Maximum.At(here, ("label", label), ("max", p.Maximum)),
                    _ => (p.Kind == PropertyKind.Integer ? IssueCodes.NotInteger : IssueCodes.NotNumber).At(here, ("label", label))
                },
                PropertyKind.Boolean => IssueCodes.NotBoolean.At(here, ("label", label)),
                PropertyKind.Date => IssueCodes.NotDate.At(here, ("label", label)),
                PropertyKind.DateTime => IssueCodes.NotDateTime.At(here, ("label", label)),
                PropertyKind.Url => IssueCodes.NotUrl.At(here, ("label", label)),
                PropertyKind.Choice => IssueCodes.NotOption.At(here, ("label", label), ("options", p.Options ?? [])),
                PropertyKind.User => IssueCodes.NotUserId.At(here, ("label", label), ("max", ContentTreeValidator.MaxIdLength)),
                PropertyKind.Embed => IssueCodes.NotEmbed.At(here, ("label", label), ("max", EmbedProviders.MaxUrlLength)),
                _ => IssueCodes.NotId.At(here, ("label", label), ("max", ContentTreeValidator.MaxIdLength))
            });
        }

        /// <summary>
        /// A lookup value <c>{ key, text, path? }</c> (<paramref name="item"/>), at <paramref name="here"/> or below it
        /// (<paramref name="rest"/>). A path that is too long is one issue: its items are not checked.
        /// </summary>
        private void LookupValue(FieldProperty p, string[] rest, string keyword, string here, JsonElement? item)
        {
            var label = p.Label;
            if (rest is ["path", _, ..] && item is { ValueKind: JsonValueKind.Object } value
                && value.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.Array
                && path.GetArrayLength() >= (p.Lookup?.MaxDepth ?? 1))
                return;
            (string, object?) labelArg = ("label", label);
            ContentIssue Key(string at) => IssueCodes.LookupKey.At(at, labelArg, ("max", ContentTreeValidator.MaxIdLength));
            ContentIssue Text(string at) => IssueCodes.LookupText.At(at, labelArg, ("max", ContentTreeValidator.MaxLookupTextLength));
            switch (rest)
            {
                case [var member] when keyword == "": // the false schema of additionalProperties: no such member
                    Add(here, IssueCodes.LookupUnknownMember, labelArg, ("name", member));
                    return;
                case [] or ["path", _] when keyword == "required":
                    Add(Key($"{here}/key"));
                    return;
                case []:
                    Add(here, IssueCodes.LookupNotItem, labelArg);
                    return;
                case ["key"] or ["path", _, "key"]:
                    Add(Key(here));
                    return;
                case ["text"] or ["path", _, "text"]:
                    Add(Text(here));
                    return;
                case ["path"]:
                    Add(here, IssueCodes.LookupPathTooLong, labelArg, ("max", (p.Lookup?.MaxDepth ?? 1) - 1));
                    return;
                case ["path", _]:
                    Add(here, IssueCodes.LookupPathItem, labelArg);
                    return;
            }
        }

        /// <summary>The value at a pointer below <paramref name="root"/>; null when there is none.</summary>
        private static JsonElement? At(JsonElement root, string[] tokens)
        {
            var at = root;
            foreach (var token in tokens)
            {
                if (at.ValueKind == JsonValueKind.Object && at.TryGetProperty(token, out var member)) at = member;
                else if (at.ValueKind == JsonValueKind.Array && int.TryParse(token, out var i) && i < at.GetArrayLength()) at = at[i];
                else return null;
            }
            return at;
        }

        /// <summary>A JSON Pointer's tokens, unescaped (RFC 6901).</summary>
        private static string[] Tokens(string pointer) =>
            pointer.Length == 0 ? [] : [.. pointer.TrimStart('#').Split('/').Skip(1).Select(t => t.Replace("~1", "/").Replace("~0", "~"))];

        private static string Pointer(string[] tokens) => string.Concat(tokens.Select(t => "/" + Escape(t)));

        private static string Escape(string key) => key.Replace("~", "~0").Replace("/", "~1");
    }
}
