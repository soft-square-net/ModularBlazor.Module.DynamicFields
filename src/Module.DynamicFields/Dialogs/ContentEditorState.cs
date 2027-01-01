using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.DynamicFields.Rendering;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.ModularBlazor.Abstractions.Lookups;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// What the edit dialog edits: one text per value (lists: one per item) and one token per style, filled from a node's
/// content and style JSON and turned back into JSON on save. Values travel as typed JSON where they parse; one that does
/// not (a number with letters) is sent as typed, so the server's check reports it at its path. Lookup values are items
/// ({ key, text }, a recursive one with its path) and travel as objects.
/// </summary>
public sealed class ContentEditorState
{
    /// <param name="isNew">
    /// A new node: a value with no saved value starts at its field's default. A saved node never takes one.
    /// </param>
    public ContentEditorState(FieldSnapshot field, JsonElement? content, JsonElement? style, bool isNew = false)
    {
        Field = field;
        Values = field.Properties.Select(p => new ValueState(p, Read(content, p.Key), isNew)).ToList();
        Styles = field.Style.Select(s => new StyleState(s, Read(style, s.Key))).ToList();
        RuleValues = ValueRulesOf.Values(field.Properties);
        HasRules = ValueLogic.HasRules(RuleValues);
        if (HasRules)
            foreach (var value in Values)
            {
                var key = value.Property.Key;
                value.RequiredNow = () => Logic().IsRequired(key);
            }
        // What the content holds for a value a rule can hide, as it came: copied now, so it outlives the element it was read from.
        if (content is { ValueKind: JsonValueKind.Object } stored)
            foreach (var value in RuleValues.Where(v => v.Rules?.VisibleWhen is not null))
                if (stored.TryGetProperty(value.Key, out var held) && held.ValueKind != JsonValueKind.Null)
                    _held[value.Key] = JsonNode.Parse(held.GetRawText())!;
        AssetSlots = AssetTexts.Slots(field.SchemaType ?? "", [.. field.Properties.Select(p => new AssetTextProperty(p.Key,
            p.Kind == PropertyKind.Asset, p.Multiple == true, p.Kind is PropertyKind.Text or PropertyKind.RichText, p.SchemaProperty))]);
        foreach (var (asset, slots) in AssetSlots)
            foreach (var (text, slot) in slots)
                _slotOf[slot] = (asset, text);
    }

    private readonly Dictionary<string, (string Asset, AssetText Text)> _slotOf = new(StringComparer.Ordinal);

    /// <summary>
    /// The values a rule can hide, as the content had them when the form opened (see <see cref="Content"/>): a value that
    /// is hidden when it is saved goes back as it was, not as typed since.
    /// </summary>
    private readonly Dictionary<string, JsonNode> _held = new(StringComparer.Ordinal);

    /// <summary>
    /// MD2: every single file value with its caption, alt and credit values ("slots"): file key → (text → slot key). An
    /// empty slot shows, and publishes, Media's text for the file; a filled one overrides it.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<AssetText, string>> AssetSlots { get; }

    /// <summary>
    /// Media's texts of the files set in this form, by file id → language → name (<c>alt</c>, <c>caption</c>,
    /// <c>credit</c>). A file that is not here is unknown (not loaded yet, or Media is not available to this user).
    /// </summary>
    public Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> MediaTexts { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The language whose Media texts the form shows and counts (null: the user's UI culture).</summary>
    public string? Language { get; set; }

    /// <summary>The file and text a value overrides, when it is a slot.</summary>
    public (string Asset, AssetText Text)? SlotOf(string key) => _slotOf.TryGetValue(key, out var slot) ? slot : null;

    /// <summary>The file id a slot's file value holds now, or null (not a slot, or no file set).</summary>
    public string? FileOfSlot(ValueState value) =>
        SlotOf(value.Property.Key) is { } slot && Values.FirstOrDefault(v => v.Property.Key == slot.Asset) is { } asset
        && asset.Text.Trim() is { Length: > 0 } id && !IsWithdrawn(asset) ? id : null;

    /// <summary>The file ids set in values that have slots: whose Media texts the form needs.</summary>
    public IReadOnlyList<string> FilesWithSlots() =>
        [.. AssetSlots.Keys.Select(k => Values.FirstOrDefault(v => v.Property.Key == k)).OfType<ValueState>().Where(v => !IsWithdrawn(v))
            .Select(v => v.Text.Trim()).Where(id => id.Length > 0).Distinct()];

    /// <summary>MD3: whether a file value holds a withdrawn file's placeholder.</summary>
    private static bool IsWithdrawn(ValueState value) => value.Property.Kind == PropertyKind.Asset && WithdrawnAsset.FromText(value.Text) is not null;

    /// <summary>
    /// What an empty slot shows: Media's text for its file in <see cref="Language"/> (or its parent language), or null
    /// (not a slot, no file, unknown, or Media has none).
    /// </summary>
    public string? Inherited(ValueState value)
    {
        if (FileOfSlot(value) is not { } file || !MediaTexts.TryGetValue(file, out var texts)) return null;
        var name = AssetTexts.Name(SlotOf(value.Property.Key)!.Value.Text);
        var culture = Language is { Length: > 0 } language ? language : CultureInfo.CurrentUICulture.Name;
        foreach (var tag in new[] { culture, culture.Split('-')[0] }.Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            if (texts.TryGetValue(tag, out var byName) && byName.TryGetValue(name, out var text) && text.Trim().Length > 0)
                return text.Trim();
        return null;
    }

    /// <summary>
    /// Whether an empty required slot is satisfied by Media ("a required alt is satisfied by either side"): its file is
    /// set and Media has the text, or Media's texts are unknown here (Content checks it at publish, when it knows them).
    /// </summary>
    public bool SatisfiedByMedia(ValueState value) =>
        FileOfSlot(value) is { } file ? !MediaTexts.ContainsKey(file) || Inherited(value) is not null
        // MD3: the texts of a withdrawn file are dropped with it; the editor is asked to replace the file, not to retype them.
        : SlotOf(value.Property.Key) is { } slot && Values.FirstOrDefault(v => v.Property.Key == slot.Asset) is { } asset && IsWithdrawn(asset);

    public FieldSnapshot Field { get; }
    public IReadOnlyList<ValueState> Values { get; }
    public IReadOnlyList<StyleState> Styles { get; }

    /// <summary>
    /// The files picked in this form, by id (from Storage's file browser or a media picker): what an Asset value shows
    /// beside its id, and what <see cref="ContentChecks"/> compares with the value's accept list.
    /// </summary>
    public Dictionary<string, PickedFile> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>What Storage says of the files whose values have rules about them, by id; a file it says nothing of is not in it.</summary>
    public Dictionary<string, FileFacts> FileFacts { get; } = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, Task<FileFacts?>> _factsAsked = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The facts of one file for <see cref="RuleChecks.Check"/>.</summary>
    public FileFacts? FactsOf(string id) => FileFacts.GetValueOrDefault(id);

    /// <summary>
    /// Asks once about each file of a value that has rules about its file, so <see cref="Checks"/> can apply them; true
    /// when something new was learned. Await it before the checks of a save.
    /// </summary>
    public async Task<bool> LoadFileFactsAsync(IServiceProvider services)
    {
        var wanted = new List<(string Id, Task<FileFacts?> Facts)>();
        foreach (var rules in RuleValues)
        {
            if (rules.Kind != nameof(PropertyKind.Asset) || rules.Rules is not { } limits || !limits.HasFileRules()) continue;
            if (Value(rules.Key) is not { } value) continue;
            var pixels = limits.MinWidth is not null || limits.MinHeight is not null;
            foreach (var id in (value.Multiple ? value.Items : [value.Text]).Select(i => i.Trim()))
            {
                if (!Guid.TryParse(id, out _) || FileFacts.ContainsKey(id)) continue;
                // Asked again only for pixels a first question did not want (two values of one file).
                var key = pixels ? id + "|px" : id;
                if (!_factsAsked.TryGetValue(key, out var asked)) _factsAsked[key] = asked = FileLinks.FactsAsync(services, id, pixels);
                wanted.Add((id, asked));
            }
        }
        var learned = false;
        foreach (var (id, asked) in wanted)
            if (await asked is { } facts && !(FileFacts.TryGetValue(id, out var known) && known == facts))
            {
                FileFacts[id] = facts;
                learned = true;
            }
        return learned;
    }

    /// <summary>The keyword concept names known in this form, by id: from pickers, Media and Keywords' lookup.</summary>
    public Dictionary<string, string> ConceptNames { get; } = new(StringComparer.Ordinal);

    private readonly HashSet<string> _namesAsked = new(StringComparer.Ordinal);

    /// <summary>Asks once for the names of the concepts among <paramref name="values"/> not known yet; true when one was found.</summary>
    public async Task<bool> LoadConceptNamesAsync(IConceptNames? source, IEnumerable<string> values, string? language)
    {
        var wanted = values.Select(v => v.Trim()).Where(v => int.TryParse(v, out _) && !ConceptNames.ContainsKey(v) && _namesAsked.Add(v)).ToList();
        if (wanted.Count == 0 || source is null) return false;
        var found = await source.GetAsync(wanted, language);
        foreach (var (id, name) in found) ConceptNames[id] = name;
        return found.Count > 0;
    }

    /// <summary>The taxonomy terms named in this form, by id: from the term picker and Taxonomies' terms lookup.</summary>
    public Dictionary<string, TermName> TermNames { get; } = new(StringComparer.Ordinal);

    private readonly HashSet<string> _termsAsked = new(StringComparer.Ordinal);

    /// <summary>Asks once for the names of the terms among <paramref name="values"/> not known yet; true when one was found.</summary>
    public async Task<bool> LoadTermNamesAsync(ILookupService? lookups, IEnumerable<string> values)
    {
        var wanted = values.Select(v => v.Trim()).Where(v => int.TryParse(v, out _) && !TermNames.ContainsKey(v) && _termsAsked.Add(v)).ToList();
        if (wanted.Count == 0 || lookups is null) return false;
        try
        {
            // A user without taxonomies.read (or a host without Taxonomies) keeps the ids.
            if (await lookups.FindAsync(TermsLookup) is null) return false;
            var found = await lookups.ResolveAsync(TermsLookup, wanted);
            foreach (var item in found)
                TermNames[item.Key] = new(item.Text, item.Extra?.GetValueOrDefault("SchemeName") ?? item.Extra?.GetValueOrDefault("schemeName"));
            return found.Count > 0;
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    private const string TermsLookup = "taxonomies.terms";

    /// <summary>A value by its key, or null.</summary>
    public ValueState? Value(string? key) => key is null ? null : Values.FirstOrDefault(v => v.Property.Key == key);

    /// <summary>Takes some values back from another editor of the same node (the image dialog), as that node's content holds them.</summary>
    public void Take(JsonElement content, IEnumerable<string> keys)
    {
        foreach (var key in keys)
            if (Value(key) is { } value) value.CopyFrom(new ValueState(value.Property, Read(content, key)));
    }

    /// <summary>
    /// The browser's checks of the values (<see cref="ContentChecks"/>): required, lengths, ranges, formats and accept.
    /// With a group, only that group's values.
    /// </summary>
    public IReadOnlyList<ContentCheck> Checks(string? group = null) => ContentChecks.Run(this, group);

    /// <summary>
    /// The content object, as it is saved: every value that has something in it, in the field's order, with its calculated
    /// values computed.
    /// <para>
    /// A value the field's rules hide now is not shown or checked, and readers never get it, but ticking "free" does not
    /// throw its price away: it is saved as the content had it when the form opened, so it is there when the value shows
    /// again. What was typed into it since is not saved (the Studio refuses a save that changes a hidden value), though the
    /// form keeps it until it closes. Nothing is kept for a hidden calculated value: it is worked out again when it shows.
    /// A value the content did not have is left out.
    /// </para>
    /// </summary>
    public JsonObject Content()
    {
        if (!HasRules) return Typed();
        var logic = Logic();
        var content = new JsonObject();
        foreach (var value in Values)
        {
            var key = value.Property.Key;
            JsonNode? json;
            if (!logic.IsVisible(key))
                json = !logic.IsCalculated(key) && _held.TryGetValue(key, out var held) ? held.DeepClone() : null;
            else if (logic.IsCalculated(key))
                json = logic.Get(key) is { } calculated ? JsonNode.Parse(calculated.GetRawText()) : null;
            else json = value.ToJson();
            if (json is not null) content[key] = json;
        }
        return content;
    }

    /// <summary>The values as the controls hold them, hidden ones too: what the rules read, and what a rebuilt form keeps.</summary>
    public JsonObject Typed()
    {
        var content = new JsonObject();
        foreach (var value in Values)
            if (value.ToJson() is { } json) content[value.Property.Key] = json;
        return content;
    }

    /// <summary>The field's values as their rules read them.</summary>
    public IReadOnlyList<LogicValue> RuleValues { get; }

    /// <summary>Whether any value of the field has a rule (calculated, shown only sometimes, ...).</summary>
    public bool HasRules { get; }

    private string? _logicFor;
    private LogicState? _logic;

    /// <summary>What the field's rules make of the values as they are now: which show, can be edited, are required, and the calculated ones.</summary>
    public LogicState Logic()
    {
        var typed = Typed().ToJsonString();
        if (_logic is null || typed != _logicFor)
        {
            _logicFor = typed;
            using var document = JsonDocument.Parse(typed);
            _logic = ValueLogic.Evaluate(RuleValues, document.RootElement.Clone());
        }
        return _logic;
    }

    /// <summary>
    /// Whether rich text is all the field holds (no other value, no style): a caller who may not change rich text then has
    /// nothing to change.
    /// </summary>
    public bool OnlyRichText => Styles.Count == 0 && Values.Count > 0 && Values.All(v => v.Property.Kind == PropertyKind.RichText);

    /// <summary>The style object: every style that is set (an unset one takes the field's default).</summary>
    public JsonObject Style()
    {
        var style = new JsonObject();
        foreach (var s in Styles)
            if (s.ToJson() is { } json) style[s.Property.Key] = json;
        return style;
    }

    /// <summary>
    /// The required values left empty, as (owner path, message): checked before asking the server. With a group, only
    /// that group's values.
    /// </summary>
    public IEnumerable<(string Path, string Message)> MissingRequired(string? group = null) =>
        Values.Where(v => v.Required && !v.HasValue && !SatisfiedByMedia(v) && InGroup(v.Property.Key, group))
            .Select(v => ($"/content/{v.Property.Key}", $"{v.Property.Label} is required."));

    /// <summary>Whether a value is in a root field's value group (no group: every value is).</summary>
    public bool InGroup(string key, string? group)
    {
        if (group is null || Field.Groups is not { Count: > 0 } groups) return true;
        var property = Field.Properties.FirstOrDefault(p => p.Key == key);
        return property is not null && (property.Group ?? groups[0].Key) == group;
    }

    /// <summary>The value or style an issue's path belongs to (/content/topics/1 → /content/topics), or null.</summary>
    public string? OwnerPath(string path)
    {
        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2 || parts[0] is not ("content" or "style")) return null;
        var key = parts[1].Replace("~1", "/").Replace("~0", "~");
        var known = parts[0] == "content" ? Values.Any(v => v.Property.Key == key) : Styles.Any(s => s.Property.Key == key);
        return known ? $"/{parts[0]}/{key}" : null;
    }

    /// <summary>
    /// After a lookup value changes: empties the values that depend on it (their parent property), all the way down,
    /// since a city of the old country is not a city of the new one.
    /// </summary>
    public void ClearDependents(ValueState changed)
    {
        foreach (var dependent in Values.Where(v => v.Lookup?.ParentProperty == changed.Property.Key && v != changed))
        {
            if (!dependent.HasValue) continue;
            dependent.Picked = null;
            dependent.Picks = [];
            ClearDependents(dependent);
        }
    }

    /// <summary>The key a dependent lookup is filtered by: its parent property's value, or null while that is empty.</summary>
    public string? ParentKey(ValueState value) =>
        value.Lookup?.ParentProperty is { } parent ? Values.FirstOrDefault(v => v.Property.Key == parent)?.Picked?.Key : null;

    private static JsonElement? Read(JsonElement? obj, string key) =>
        obj is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(key, out var v) && v.ValueKind != JsonValueKind.Null ? v : null;

    /// <summary>Content's published posts, which Reference values pick from.</summary>
    public const string PostsLookup = "content.posts";

    /// <summary>
    /// The keys a picker must not list because they are the item being edited: the post itself in Content's posts lookup
    /// (a Reference, or a Lookup value bound to <c>content.posts</c>), so a post can't reference itself. Content keys that
    /// lookup by the post id, the same id callers pass as <c>postId</c>. Null when nothing is excluded (no post, or
    /// another lookup).
    /// </summary>
    public static IReadOnlyCollection<string>? SelfKeys(LookupBinding? lookup, string? postId) =>
        lookup is not null && string.Equals(lookup.Key, PostsLookup, StringComparison.OrdinalIgnoreCase) && postId?.Trim() is { Length: > 0 } post
            ? [post]
            : null;

    /// <summary>One content value as the controls hold it.</summary>
    public sealed class ValueState
    {
        public ValueState(FieldProperty property, JsonElement? value, bool isNew = false)
        {
            Property = property;
            _lookup = property.Kind == PropertyKind.Reference ? ReferenceBinding(property.Reference) : property.Lookup;
            if (IsLookup)
            {
                if (Multiple)
                {
                    if (value is { ValueKind: JsonValueKind.Array } list) Picks = [.. list.EnumerateArray().Select(ToItem).OfType<LookupItem>()];
                }
                else if (value is { } one && ToItem(one) is { } item)
                {
                    if (Lookup?.Recursive == true)
                        Path = [.. (one.TryGetProperty("path", out var path) && path.ValueKind == JsonValueKind.Array
                            ? path.EnumerateArray().Select(ToItem).OfType<LookupItem>() : []), item];
                    else Picked = item;
                }
            }
            else if (Multiple)
            {
                if (value is { ValueKind: JsonValueKind.Array } array) Items.AddRange(array.EnumerateArray().Select(ToText));
                if (!IsChoice && Items.Count == 0) Items.Add("");
            }
            else if (property.Kind == PropertyKind.Boolean)
                Flag = value is { } b ? b.ValueKind == JsonValueKind.True : isNew && property.Default == "true";
            else if (value is { } v) Text = ToText(v);
            else if (isNew && property.Default is { } fallback) Text = DefaultText(fallback);
            else Text = "";
        }

        /// <summary>
        /// The text of a default as the control holds it. "now" is the editor's local time when the node is created
        /// (the same as a datetime-local input). A literal DateTime is an ISO 8601 value shown in local time.
        /// </summary>
        private string DefaultText(string fallback)
        {
            var now = DateTimeOffset.Now;
            if (fallback == FieldProperty.DefaultNow)
                return Property.Kind == PropertyKind.Date ? now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                    : now.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
            if (Property.Kind == PropertyKind.DateTime && DateTimeOffset.TryParse(fallback, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at))
                return at.ToLocalTime().ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
            return fallback;
        }

        /// <summary>
        /// The text the editor shows: the value in the property's Format when one is set (a Date or DateTime), else the
        /// canonical text the browser's date control uses. A value that does not parse is shown as typed.
        /// </summary>
        public string Display
        {
            get => Property.Format is null || Text.Length == 0 ? Text : ToDisplay(Text);
            set => Text = Property.Format is null ? value : FromDisplay(value);
        }

        private string ToDisplay(string canonical) => Property.Kind switch
        {
            PropertyKind.Date when DateOnly.TryParseExact(canonical, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) =>
                d.ToString(Property.Format, CultureInfo.InvariantCulture),
            PropertyKind.DateTime when DateTime.TryParseExact(canonical, "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) =>
                dt.ToString(Property.Format, CultureInfo.InvariantCulture),
            _ => canonical
        };

        private string FromDisplay(string typed)
        {
            var text = typed.Trim();
            if (text.Length == 0) return "";
            return Property.Kind switch
            {
                PropertyKind.Date when DateOnly.TryParseExact(text, Property.Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) =>
                    d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                PropertyKind.DateTime when DateTime.TryParseExact(text, Property.Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) =>
                    dt.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                _ => typed // not in the format: kept as typed, and the server's check reports it at its path
            };
        }

        public FieldProperty Property { get; }
        public bool Multiple => Property.Multiple == true;
        /// <summary>Whether the value must be filled in: now, when the field has rules (required only while something holds, or not while hidden).</summary>
        public bool Required => RequiredNow?.Invoke() ?? Property.Required == true;
        internal Func<bool>? RequiredNow { get; set; }
        public bool IsChoice => Property.Kind == PropertyKind.Choice;
        private readonly LookupBinding? _lookup;

        /// <summary>A lookup value, or a post reference (an item of Content's posts lookup, picked the same way).</summary>
        public bool IsLookup => _lookup is not null && Property.Kind is PropertyKind.Lookup or PropertyKind.Reference;
        public LookupBinding? Lookup => _lookup;

        /// <summary>
        /// How a Reference value is picked: the posts picker (Content's <c>content.posts</c>, live posts, newest first),
        /// limited to the property's post kinds; the server checks the same.
        /// </summary>
        public static LookupBinding ReferenceBinding(ReferenceTarget? target) => new()
        {
            Key = PostsLookup,
            Mode = LookupMode.Picker,
            AllowUserFilters = true,
            PresetFilters = target?.PostKinds is { Count: > 0 } kinds ? [new LookupPresetFilter { Field = "Kind", Op = "in", Values = kinds }] : null
        };

        /// <summary>A single lookup value.</summary>
        public LookupItem? Picked { get; set; }

        /// <summary>A multiple lookup's values.</summary>
        public IReadOnlyList<LookupItem> Picks { get; set; } = [];

        /// <summary>A recursive lookup's value: the path from the root, its last item being the value.</summary>
        public IReadOnlyList<LookupItem> Path { get; set; } = [];

        /// <summary>What a picker shows as selected.</summary>
        public IReadOnlyList<LookupItem> Selection => Multiple ? Picks : Picked is { } one ? [one] : [];

        public string Text { get; set; } = "";
        public bool Flag { get; set; }
        public List<string> Items { get; } = [];

        /// <summary>Holds what <paramref name="other"/> (the same value, read elsewhere) holds.</summary>
        public void CopyFrom(ValueState other)
        {
            Text = other.Text;
            Flag = other.Flag;
            Picked = other.Picked;
            Picks = other.Picks;
            Path = other.Path;
            Items.Clear();
            Items.AddRange(other.Items);
        }

        public bool HasValue => IsLookup
            ? Multiple ? Picks.Count > 0 : Lookup!.Recursive == true ? Path.Count > 0 : Picked is not null
            : Multiple ? Items.Any(i => i.Trim().Length > 0) : Property.Kind == PropertyKind.Boolean || Text.Trim().Length > 0;

        public JsonNode? ToJson()
        {
            if (IsLookup)
            {
                if (Multiple) return Picks.Count == 0 ? null : new JsonArray([.. Picks.Select(Node)]);
                if (Lookup!.Recursive == true)
                {
                    if (Path.Count == 0) return null;
                    var leaf = Node(Path[^1]);
                    if (Path.Count > 1) leaf["path"] = new JsonArray([.. Path.Take(Path.Count - 1).Select(Node)]);
                    return leaf;
                }
                return Picked is null ? null : Node(Picked);
            }
            if (Property.Kind == PropertyKind.Boolean && !Multiple) return Flag;
            if (!Multiple) return Text.Trim().Length == 0 ? null : Item(Text);
            var items = Items.Where(i => i.Trim().Length > 0).Select(Item).ToArray();
            return items.Length == 0 ? null : new JsonArray(items);
        }

        private JsonNode? Item(string text)
        {
            var t = Property.Kind is PropertyKind.RichText ? text : text.Trim();
            return Property.Kind switch
            {
                // MD3: a withdrawn file's placeholder travels back as the object it is.
                PropertyKind.Asset when WithdrawnAsset.FromText(t) is not null => JsonNode.Parse(t),
                PropertyKind.Integer when long.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
                PropertyKind.Decimal when decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) => d,
                PropertyKind.Boolean when bool.TryParse(t, out var b) => b,
                // datetime-local has no offset: the browser's own applies.
                PropertyKind.DateTime when DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local) =>
                    new DateTimeOffset(local).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture),
                _ => t
            };
        }

        private static JsonObject Node(LookupItem item) => new() { ["key"] = item.Key, ["text"] = item.Text };

        private static LookupItem? ToItem(JsonElement v) =>
            v.ValueKind == JsonValueKind.Object && v.TryGetProperty("key", out var key) && key.ValueKind == JsonValueKind.String
                ? new LookupItem(key.GetString()!, v.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : key.GetString()!)
                : null;

        private string ToText(JsonElement v) => v.ValueKind switch
        {
            JsonValueKind.String when Property.Kind == PropertyKind.DateTime
                && DateTimeOffset.TryParse(v.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) =>
                at.ToLocalTime().ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
            JsonValueKind.String => v.GetString() ?? "",
            JsonValueKind.Number => v.GetRawText(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => v.GetRawText()
        };
    }

    /// <summary>One style as the selects hold it: a token for every width, or one per breakpoint.</summary>
    public sealed class StyleState
    {
        public static IReadOnlyList<string> Breakpoints { get; } = ["sm", "md", "lg", "xl"];

        public StyleState(StyleProperty property, JsonElement? value)
        {
            Property = property;
            if (value is { ValueKind: JsonValueKind.String } token) Base = token.GetString() ?? "";
            else if (value is { ValueKind: JsonValueKind.Object } points)
            {
                foreach (var point in points.EnumerateObject())
                {
                    var text = point.Value.ValueKind == JsonValueKind.String ? point.Value.GetString() ?? "" : "";
                    if (point.Name == "base") Base = text;
                    else PerBreakpoint[point.Name] = text;
                }
                ByBreakpoint = PerBreakpoint.Count > 0;
            }
        }

        public StyleProperty Property { get; }
        public bool Responsive => Property.Responsive == true;

        /// <summary>The style's type (a version published before types: as the migration types it, for its picker).</summary>
        public StyleType Type => Builder.FieldBuilderState.UpgradedType(Property.Key, Property.Type ?? StyleType.Token, Property.Values);
        public string Base { get; set; } = "";
        public bool ByBreakpoint { get; set; }
        public Dictionary<string, string> PerBreakpoint { get; } = [];

        public JsonNode? ToJson()
        {
            var points = Responsive && ByBreakpoint
                ? PerBreakpoint.Where(p => p.Value.Length > 0).ToDictionary(p => p.Key, p => p.Value)
                : [];
            if (points.Count == 0) return Base.Length == 0 ? null : Base;

            var json = new JsonObject();
            if (Base.Length > 0) json["base"] = Base;
            foreach (var point in Breakpoints)
                if (points.TryGetValue(point, out var token)) json[point] = token;
            return json;
        }
    }
}
