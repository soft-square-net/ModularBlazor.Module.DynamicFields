using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>
/// One display being edited in the field builder's Displays tab: its title, the field versions it fits and a tree per
/// device (Default always; Mobile, Tablet, Desktop and AMP optional). The trees are the API's own nodes
/// (<see cref="DisplayNode"/>), changed in place; every node gets an id when it is added, so the selection, the outline
/// and the API's issues (JSON Pointers such as <c>/trees/default/children/0/as</c>) find it again.
/// </summary>
public sealed class DisplayEditor
{
    /// <summary>The devices a display may hold a tree for, in the switcher's order.</summary>
    public static readonly RM.Device[] Devices = [RM.Device.Default, RM.Device.Mobile, RM.Device.Tablet, RM.Device.Desktop, RM.Device.Amp];

    /// <summary>The API's limits (docs/displays.md): nodes per tree and nesting depth.</summary>
    public const int MaxNodes = 200, MaxDepth = 12;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public DisplayEditor(string key, IDictionary<string, string>? title, string? fits, DisplayTrees trees)
    {
        Key = key;
        Title = new Dictionary<string, string>(title ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        Fits = fits;
        _trees[RM.Device.Default] = trees.Default ?? new DisplayNode { Kind = "stack" };
        if (trees.Mobile is { } m) _trees[RM.Device.Mobile] = m;
        if (trees.Tablet is { } t) _trees[RM.Device.Tablet] = t;
        if (trees.Desktop is { } d) _trees[RM.Device.Desktop] = d;
        if (trees.Amp is { } a) _trees[RM.Device.Amp] = a;
        foreach (var tree in _trees.Values) EnsureIds(tree);
    }

    /// <summary>A copy of a display the API served (its draft or a revision).</summary>
    public static DisplayEditor From(DisplayDetailDto detail) =>
        new DisplayEditor(detail.Key, detail.Title, detail.Fits, Clone(detail.Trees)).WithLibrary(detail.Description, detail.Tags, detail.PreviewAssetId);

    /// <summary>Sets the template library's metadata (description, tags, preview image) and returns this editor.</summary>
    public DisplayEditor WithLibrary(IDictionary<string, string>? description, IEnumerable<string>? tags, string? previewAssetId)
    {
        Description.Clear();
        foreach (var (language, text) in description ?? new Dictionary<string, string>()) Description[language] = text;
        Tags = [.. tags ?? []];
        PreviewAssetId = previewAssetId;
        return this;
    }

    /// <summary>What the display is for, per language (the template library's cards); Arabic first in the builder.</summary>
    public Dictionary<string, string> Description { get; } = new(StringComparer.Ordinal);

    /// <summary>The template library's tags (<c>long-read</c>, <c>مقال-طويل</c>).</summary>
    public List<string> Tags { get; set; } = [];

    /// <summary>A curated preview image, a Storage file id; null: the library draws a live or skeleton preview.</summary>
    public string? PreviewAssetId { get; set; }

    /// <summary>Tags from a comma-separated text (Arabic commas too), trimmed, duplicates dropped; the API normalizes them.</summary>
    public static List<string> ParseTags(string? text) =>
        [.. (text ?? "").Split([',', '،', ';', '؛'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal)];

    /// <summary>A new display from rendering's model (a starter display or a field's starter layout).</summary>
    public static DisplayEditor From(string key, IReadOnlyDictionary<string, string>? title, RM.DisplayTrees trees) =>
        new(key, title?.ToDictionary(p => p.Key, p => p.Value), null,
            JsonSerializer.Deserialize<DisplayTrees>(JsonSerializer.Serialize(trees, Json), Json)!);

    public string Key { get; }
    public Dictionary<string, string> Title { get; }

    /// <summary>The field versions the draft says it fits ("^3", "3", "3-5"); null: from the newest published version on.</summary>
    public string? Fits { get; set; }

    private readonly Dictionary<RM.Device, DisplayNode> _trees = [];

    /// <summary>The device's own tree, or null when it has none (it then uses <see cref="SourceOf"/>'s).</summary>
    public DisplayNode? Tree(RM.Device device) => _trees.GetValueOrDefault(device);

    public bool HasTree(RM.Device device) => _trees.ContainsKey(device);

    /// <summary>The device whose tree a device renders: its own, else its fallback (AMP → Mobile → Default; Tablet → Desktop → Default).</summary>
    public RM.Device SourceOf(RM.Device device) => device switch
    {
        RM.Device.Amp => HasTree(RM.Device.Amp) ? RM.Device.Amp : HasTree(RM.Device.Mobile) ? RM.Device.Mobile : RM.Device.Default,
        RM.Device.Mobile => HasTree(RM.Device.Mobile) ? RM.Device.Mobile : RM.Device.Default,
        RM.Device.Tablet => HasTree(RM.Device.Tablet) ? RM.Device.Tablet : HasTree(RM.Device.Desktop) ? RM.Device.Desktop : RM.Device.Default,
        RM.Device.Desktop => HasTree(RM.Device.Desktop) ? RM.Device.Desktop : RM.Device.Default,
        _ => RM.Device.Default
    };

    /// <summary>"Copy the Default tree into this device": the device gets its own tree, a copy of Default (ids kept, so overrides still name its nodes).</summary>
    public DisplayNode CopyDefaultInto(RM.Device device)
    {
        if (device == RM.Device.Default) throw new InvalidOperationException("Default is the tree others copy.");
        var copy = Clone(_trees[RM.Device.Default]);
        _trees[device] = copy;
        return copy;
    }

    /// <summary>"Remove this device's tree": the device falls back again (Default's tree can't be removed).</summary>
    public bool RemoveTree(RM.Device device) => device != RM.Device.Default && _trees.Remove(device);

    /// <summary>The trees as they are now (undo).</summary>
    public IReadOnlyDictionary<RM.Device, string> Snapshot() => _trees.ToDictionary(t => t.Key, t => JsonSerializer.Serialize(t.Value, Json));

    public void Restore(IReadOnlyDictionary<RM.Device, string> trees)
    {
        _trees.Clear();
        foreach (var (device, tree) in trees) _trees[device] = JsonSerializer.Deserialize<DisplayNode>(tree, Json)!;
    }

    // ───────────── nodes ─────────────

    /// <summary>The kinds that hold nested nodes (a custom kind may too).</summary>
    public static bool MayNest(string? kind) => kind is "stack" or "row" or "grid" or "media" or "link" or "tabs" or "tab" || !NodeKindCatalog.IsBuiltIn(kind);

    public static IEnumerable<DisplayNode> Walk(DisplayNode node)
    {
        yield return node;
        foreach (var child in node.Children ?? [])
            foreach (var n in Walk(child)) yield return n;
    }

    public static int Count(DisplayNode tree) => Walk(tree).Count();

    public DisplayNode? Find(RM.Device device, string? id) =>
        id is null || Tree(device) is not { } tree ? null : Walk(tree).FirstOrDefault(n => n.Id == id);

    /// <summary>The node holding <paramref name="node"/> in a tree, or null for the root (or a node not in it).</summary>
    public static DisplayNode? ParentOf(DisplayNode tree, DisplayNode node) =>
        Walk(tree).FirstOrDefault(n => n.Children?.Contains(node) == true);

    /// <summary>
    /// Adds a node of <paramref name="kind"/>: inside <paramref name="target"/> when it may nest, else after it in its
    /// parent; at the root's end with no target. A value node starts bound to <paramref name="property"/>.
    /// </summary>
    public DisplayNode Add(RM.Device device, DisplayNode? target, string kind, string? property = null, string? shownAs = null)
    {
        var tree = Tree(device) ?? throw new InvalidOperationException($"{device} has no tree of its own.");
        var parent = target is null || MayNest(target.Kind) ? target ?? tree : ParentOf(tree, target) ?? tree;
        if (!MayNest(parent.Kind)) throw new InvalidOperationException($"A {parent.Kind} node holds no nested nodes.");
        var index = target is null || ReferenceEquals(parent, target) ? int.MaxValue : parent.Children?.ToList().IndexOf(target) + 1 ?? 0;
        if (kind == "tab" && TabsAround(tree, parent) is null) kind = "tabs"; // a page needs its tabs: they come with two
        (parent, index) = Place(tree, kind, parent, index)!.Value;

        var node = new DisplayNode { Kind = kind, Id = NewId(tree) };
        if (kind == "value")
        {
            node.Property = property;
            node.As = shownAs;
        }
        else if (kind == "text")
        {
            node.Text = new Dictionary<string, string> { ["en"] = "Text", ["ar"] = "نص" };
        }

        else if (kind == "tabs") node.Children = [Page(1), Page(2)];
        else if (kind == "tab") node.Label = PageTitle((parent.Children?.Count ?? 0) + 1);

        var list = (parent.Children ?? []).ToList();
        list.Insert(Math.Clamp(index, 0, list.Count), node);
        parent.Children = list;
        return node;
    }

    private static DisplayNode Page(int number, params DisplayNode[] nodes) => new()
    {
        Kind = "tab", Id = "n" + Guid.NewGuid().ToString("N")[..8], Label = PageTitle(number), Children = nodes.Length == 0 ? null : [.. nodes]
    };

    private static Dictionary<string, string> PageTitle(int number) => new() { ["en"] = $"Tab {number}", ["ar"] = $"تبويب {number}" };

    /// <summary>The tabs node a tab page put at <paramref name="at"/> would join: it, or the nearest one around it.</summary>
    private static DisplayNode? TabsAround(DisplayNode tree, DisplayNode? at)
    {
        while (at is not null && at.Kind != "tabs") at = ParentOf(tree, at);
        return at;
    }

    /// <summary>
    /// Where a node of <paramref name="kind"/> asked for in <paramref name="parent"/> goes, as a tabs node holds only tab
    /// pages: a page joins the tabs around the place, after the page the place is in (null when there are none), and
    /// anything else put in tabs goes into their first page.
    /// </summary>
    private static (DisplayNode Parent, int Index)? Place(DisplayNode tree, string kind, DisplayNode parent, int index)
    {
        if (kind == "tab")
        {
            if (parent.Kind == "tabs") return (parent, index);
            if (TabsAround(tree, parent) is not { } tabs) return null;
            return (tabs, tabs.Children!.ToList().FindIndex(p => Walk(p).Contains(parent)) + 1);
        }
        if (parent.Kind != "tabs") return (parent, index);
        if (parent.Children is not { Count: > 0 }) parent.Children = [Page(1)];
        return (parent.Children.First(), int.MaxValue);
    }

    /// <summary>Removes a node and what it holds (the root stays: a tree always has one).</summary>
    public bool Remove(RM.Device device, DisplayNode node)
    {
        if (Tree(device) is not { } tree || ParentOf(tree, node) is not { } parent) return false;
        parent.Children = [.. parent.Children!.Where(n => !ReferenceEquals(n, node))];
        return true;
    }

    /// <summary>One place earlier (<paramref name="by"/> -1) or later (+1) among its siblings.</summary>
    public bool Move(RM.Device device, DisplayNode node, int by)
    {
        if (Tree(device) is not { } tree || ParentOf(tree, node) is not { } parent) return false;
        var list = parent.Children!.ToList();
        var at = list.IndexOf(node);
        var to = at + by;
        if (to < 0 || to >= list.Count) return false;
        list.RemoveAt(at);
        list.Insert(to, node);
        parent.Children = list;
        return true;
    }

    /// <summary>
    /// Moves a node into <paramref name="parent"/> at <paramref name="index"/> (clamped): drag to nest. Refused when the
    /// parent can't nest, is the node itself or lies inside it, or when the node is the root.
    /// </summary>
    public bool MoveTo(RM.Device device, DisplayNode node, DisplayNode parent, int index)
    {
        if (Tree(device) is not { } tree || ParentOf(tree, node) is not { } from) return false;
        if (!MayNest(parent.Kind) || Walk(node).Contains(parent)) return false;
        if (Place(tree, node.Kind!, parent, index) is not { } place || Walk(node).Contains(place.Parent)) return false;
        (parent, index) = place;
        var oldList = from.Children!.ToList();
        var oldIndex = oldList.IndexOf(node);
        oldList.RemoveAt(oldIndex);
        from.Children = oldList;
        if (ReferenceEquals(from, parent) && oldIndex < index) index--;
        var list = (parent.Children ?? []).ToList();
        list.Insert(Math.Clamp(index, 0, list.Count), node);
        parent.Children = list;
        return true;
    }

    /// <summary>Wraps the root in a new layout node (the root becomes its first child): how a tree gets a new top.</summary>
    public DisplayNode WrapRoot(RM.Device device, string kind)
    {
        var tree = Tree(device) ?? throw new InvalidOperationException($"{device} has no tree of its own.");
        var root = new DisplayNode { Kind = kind, Id = NewId(tree), Children = [tree] };
        _trees[device] = root;
        return root;
    }

    /// <summary>Changes a node's kind, dropping what the new kind doesn't have (nested nodes stay only where it may nest).</summary>
    public static void ChangeKind(DisplayNode node, string kind)
    {
        // A tabs node holds only tab pages, and a page stands only in one: what it holds changes with it.
        if (kind == "tabs" && node.Kind != "tabs")
            node.Children = node.Children is { Count: > 0 } held ? [.. held.Select((n, i) => Page(i + 1, n))] : [Page(1), Page(2)];
        else if (node.Kind == "tabs" && kind != "tabs")
            foreach (var page in node.Children ?? []) ChangeKind(page, "stack");
        node.Kind = kind;
        if (kind != "value")
        {
            node.As = null;
            node.Placeholder = null;
            if (kind != "tab") node.Label = null;
            if (kind != "link") node.Property = null;
        }
        if (kind != "text") node.Text = null;
        if (kind != "children")
        {
            node.Only = node.Except = node.First = null;
            node.Displays = null;
            node.Default = null;
            node.Limit = null;
        }
        if (!MayNest(kind)) node.Children = null;
    }

    private static string NewId(DisplayNode tree)
    {
        var used = Walk(tree).Select(n => n.Id).OfType<string>().ToHashSet(StringComparer.Ordinal);
        string id;
        do id = "n" + Guid.NewGuid().ToString("N")[..8]; while (used.Contains(id));
        return id;
    }

    /// <summary>Gives every node without an id one (the API would, but the editor needs them first).</summary>
    public static void EnsureIds(DisplayNode tree)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in Walk(tree))
            if (node.Id is not { Length: > 0 } id || !used.Add(id))
            {
                do node.Id = "n" + Guid.NewGuid().ToString("N")[..8]; while (!used.Add(node.Id));
            }
    }

    // ───────────── the API's issues ─────────────

    /// <summary>A node's JSON Pointer in the draft, as the API names it: <c>/trees/{device}/children/0/children/2</c>.</summary>
    public string? PathOf(RM.Device device, DisplayNode node)
    {
        if (Tree(device) is not { } tree) return null;
        var path = PathIn(tree, node, Root(device));
        return path;
    }

    private static string Root(RM.Device device) => $"/trees/{device.ToString().ToLowerInvariant()}";

    private static string? PathIn(DisplayNode at, DisplayNode node, string path)
    {
        if (ReferenceEquals(at, node)) return path;
        var children = at.Children ?? [];
        for (var i = 0; i < children.Count; i++)
            if (PathIn(children[i], node, $"{path}/children/{i}") is { } found) return found;
        return null;
    }

    /// <summary>
    /// The node an issue is about: the deepest node whose pointer starts the issue's path (<c>/trees/default/children/1/as</c>
    /// is about the root's second child); null when it names no node of that device's tree.
    /// </summary>
    public DisplayNode? NodeOf(RM.Device device, string issuePath)
    {
        if (Tree(device) is not { } tree) return null;
        var root = Root(device);
        if (!issuePath.StartsWith(root, StringComparison.Ordinal)) return null;
        var rest = issuePath[root.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries);
        var node = tree;
        for (var i = 0; i + 1 < rest.Length; i += 2)
        {
            if (rest[i] != "children" || !int.TryParse(rest[i + 1], out var index) || node.Children is not { } list || index >= list.Count) break;
            node = list[index];
        }
        return node;
    }

    /// <summary>The device a path's tree is (<c>/trees/mobile/...</c>), or null.</summary>
    public static RM.Device? DeviceOf(string issuePath)
    {
        foreach (var device in Devices)
        {
            var root = Root(device);
            if (issuePath == root || issuePath.StartsWith(root + "/", StringComparison.Ordinal)) return device;
        }
        return null;
    }

    /// <summary>
    /// The issues in a refusal's text: the API joins its check's errors with "; ", each "{path}: {message}". Text that
    /// names no path comes back with an empty path (shown on the display, not on a node).
    /// </summary>
    public static IReadOnlyList<DisplayIssue> ParseIssues(string? detail)
    {
        if (string.IsNullOrWhiteSpace(detail)) return [];
        var issues = new List<DisplayIssue>();
        foreach (var part in detail.Split("; /", StringSplitOptions.RemoveEmptyEntries))
        {
            var text = issues.Count == 0 || part.StartsWith('/') ? part : "/" + part;
            var colon = text.IndexOf(": ", StringComparison.Ordinal);
            if (text.StartsWith('/') && colon > 0 && !text[..colon].Contains(' '))
                issues.Add(new DisplayIssue { Path = text[..colon], Message = text[(colon + 2)..] });
            else
                issues.Add(new DisplayIssue { Path = "", Message = text });
        }
        return issues;
    }

    /// <summary>A text in one language (titles, labels, static text), or null.</summary>
    public static string? TextIn(IDictionary<string, string>? texts, string language) =>
        texts is not null && texts.TryGetValue(language, out var text) ? text : null;

    // ───────────── out ─────────────

    public DisplayTrees ToTrees() => new()
    {
        Default = Clone(_trees[RM.Device.Default]),
        Mobile = Tree(RM.Device.Mobile) is { } m ? Clone(m) : null,
        Tablet = Tree(RM.Device.Tablet) is { } t ? Clone(t) : null,
        Desktop = Tree(RM.Device.Desktop) is { } d ? Clone(d) : null,
        Amp = Tree(RM.Device.Amp) is { } a ? Clone(a) : null,
    };

    /// <summary>What <c>PUT .../draft</c> saves. Titles with no text are left out.</summary>
    public DisplayDraft ToDraft() => new()
    {
        Title = Title.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim()),
        Fits = string.IsNullOrWhiteSpace(Fits) ? null : Fits.Trim(),
        Trees = ToTrees(),
        Description = Description.Any(p => !string.IsNullOrWhiteSpace(p.Value))
            ? Description.Where(p => !string.IsNullOrWhiteSpace(p.Value)).ToDictionary(p => p.Key, p => p.Value.Trim())
            : null,
        Tags = Tags.Count > 0 ? [.. Tags] : null,
        PreviewAssetId = string.IsNullOrWhiteSpace(PreviewAssetId) ? null : PreviewAssetId.Trim()
    };

    /// <summary>The draft as rendering reads it, for the live preview (the API's JSON, read by rendering's model).</summary>
    public RM.ResolvedDisplay ToRendered() =>
        new(Key, 0, Title, Fits, JsonSerializer.Deserialize<RM.DisplayTrees>(JsonSerializer.Serialize(ToTrees(), Json), RM.RenderJson.Options)!, IsDraft: true);

    /// <summary>The draft as text: what tells whether it changed since it was loaded or saved.</summary>
    public string Signature() => JsonSerializer.Serialize(ToDraft(), Json);

    public static T Clone<T>(T value) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, Json), Json)!;

    // ───────────── tokens, options and conditions as editable values ─────────────

    /// <summary>A token's plain value (a responsive one: its base), or null.</summary>
    public static string? Token(DisplayNode node, string name) =>
        TokensOf(node).TryGetPropertyValue(name, out var v) && v is not null
            ? v is JsonValue value && value.TryGetValue<string>(out var s) ? s : v is JsonObject o && o["base"] is JsonValue b && b.TryGetValue<string>(out var bs) ? bs : null
            : null;

    /// <summary>Whether a token holds values per breakpoint (edited as JSON).</summary>
    public static bool IsResponsive(DisplayNode node, string name) => TokensOf(node)[name] is JsonObject;

    /// <summary>Sets a token's plain value (null or empty: removes it).</summary>
    public static void SetToken(DisplayNode node, string name, string? value)
    {
        var tokens = TokensOf(node);
        if (string.IsNullOrEmpty(value)) tokens.Remove(name);
        else tokens[name] = value;
        node.Tokens = tokens.Count == 0 ? null : JsonSerializer.SerializeToElement(tokens);
    }

    /// <summary>The page widths a token may change at, narrowest first, and from how many pixels each applies.</summary>
    public static IReadOnlyList<(string Name, int From)> Widths { get; } = [("base", 0), ("sm", 640), ("md", 768), ("lg", 1024), ("xl", 1280)];

    /// <summary>The value a token sets at exactly this width, or null.</summary>
    public static string? TokenAt(DisplayNode node, string name, string width) =>
        TokensOf(node)[name] switch
        {
            JsonObject o => o[width] is JsonValue v && v.TryGetValue<string>(out var s) ? s : null,
            JsonValue v when width == "base" && v.TryGetValue<string>(out var s) => s,
            _ => null
        };

    /// <summary>The value a token has on a page of this width: the one set there, else at the nearest narrower width.</summary>
    public static string? TokenOn(DisplayNode node, string name, string width)
    {
        string? value = null;
        foreach (var (at, _) in Widths)
        {
            value = TokenAt(node, name, at) ?? value;
            if (at == width) break;
        }
        return value;
    }

    /// <summary>Sets a token at one width (null or empty: as the narrower width). A token left without values is removed.</summary>
    public static void SetTokenAt(DisplayNode node, string name, string width, string? value)
    {
        var tokens = TokensOf(node);
        var values = Widths.Select(w => (w.Name, Value: w.Name == width ? value : TokenAt(node, name, w.Name))).Where(w => !string.IsNullOrEmpty(w.Value)).ToList();
        tokens.Remove(name);
        if (values.Count > 0) tokens[name] = new JsonObject(values.Select(w => KeyValuePair.Create(w.Name, (JsonNode?)w.Value)));
        node.Tokens = tokens.Count == 0 ? null : JsonSerializer.SerializeToElement(tokens);
    }

    /// <summary>
    /// Makes a count of columns differ by page width, or one value again (the widest page's). Several columns start as
    /// one on narrow pages and all of them from 768 px; other values start as they are.
    /// </summary>
    public static void SetByWidth(DisplayNode node, string name, bool byWidth)
    {
        if (byWidth == IsResponsive(node, name)) return;
        var value = TokenOn(node, name, "xl");
        if (!byWidth)
        {
            SetToken(node, name, value);
            return;
        }
        if (name == "columns" && value is not (null or "1"))
        {
            SetTokenAt(node, name, "base", "1");
            SetTokenAt(node, name, "md", value);
        }
        else SetTokenAt(node, name, "base", value ?? "1");
    }

    public static JsonObject TokensOf(DisplayNode node) =>
        node.Tokens is { ValueKind: JsonValueKind.Object } t ? JsonNode.Parse(t.GetRawText())!.AsObject() : [];

    public static string? Option(DisplayNode node, string name) =>
        node.Options is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText()
            : null;

    /// <summary>Sets an option (a number when it reads as one; null or empty: removes it).</summary>
    public static void SetOption(DisplayNode node, string name, string? value)
    {
        var options = node.Options is { ValueKind: JsonValueKind.Object } o ? JsonNode.Parse(o.GetRawText())!.AsObject() : [];
        if (string.IsNullOrWhiteSpace(value)) options.Remove(name);
        else options[name] = int.TryParse(value, out var n) ? JsonValue.Create(n) : JsonValue.Create(value.Trim());
        node.Options = options.Count == 0 ? null : JsonSerializer.SerializeToElement(options);
    }

    /// <summary>A JSON value as text for an editor (indented), or "".</summary>
    public static string ToText(object? value) =>
        value is null || value is JsonElement { ValueKind: JsonValueKind.Undefined or JsonValueKind.Null } ? ""
            : JsonSerializer.Serialize(value, new JsonSerializerOptions(Json) { WriteIndented = true });

    /// <summary>Reads an editor's JSON text (empty: null); throws <see cref="JsonException"/> when it isn't JSON.</summary>
    public static T? FromText<T>(string? text) where T : class =>
        string.IsNullOrWhiteSpace(text) ? null : JsonSerializer.Deserialize<T>(text, Json);

    public static JsonElement? ElementFromText(string? text) =>
        string.IsNullOrWhiteSpace(text) ? null : JsonDocument.Parse(text).RootElement.Clone();
}
