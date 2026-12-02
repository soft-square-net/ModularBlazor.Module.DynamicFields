using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using Microsoft.AspNetCore.Components;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering.Nodes;

/// <summary>
/// Registers a custom display node kind that a tree can't express (<c>embed</c>, <c>carousel</c>, <c>seo.related</c>),
/// like <c>MenuLink</c>:
/// <code>[assembly: DisplayNode("embed", typeof(EmbedNode), Amp = typeof(EmbedNodeAmp), Accepts = new[] { PropertyKind.Url }, Title = "Embed")]</code>
/// <see cref="Component"/> and <see cref="Amp"/> are components with a <c>[Parameter] DisplayNodeContext Context</c>.
/// Without <see cref="Amp"/> the kind renders nothing on AMP pages but its nested nodes. A tree that names a kind no
/// loaded assembly registers shows its bound value as a plain value, then its nested nodes.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class DisplayNodeAttribute(string kind, Type component) : Attribute
{
    public string Kind { get; } = kind;
    public Type Component { get; } = component;
    public Type? Amp { get; set; }

    /// <summary>The property kinds it may bind (none: it binds none).</summary>
    public PropertyKind[]? Accepts { get; set; }

    public string? Title { get; set; }
}

/// <summary>What a custom node's component gets: the node, the content and its field, the page's settings and its nested nodes rendered.</summary>
public sealed record DisplayNodeContext(
    DisplayNode Node,
    RenderContent Content,
    RenderField Field,
    string Culture,
    bool Amp,
    RenderMode Mode,
    RenderSources Sources,
    PageInfo Page,
    RenderFragment? Nested)
{
    public RenderProperty? Property => Field.Property(Node.Property);

    public JsonElement Value => Node.Property is { } p && Content.Content.ValueKind == JsonValueKind.Object && Content.Content.TryGetProperty(p, out var v) ? v : default;
}

/// <summary>A registered custom kind.</summary>
public sealed record DisplayNodeKind(string Kind, Type Component, Type? Amp, IReadOnlyList<PropertyKind> Accepts, string? Title, string Assembly);

/// <summary>
/// The custom node kinds registered by <see cref="DisplayNodeAttribute"/>: from given assemblies, or
/// (<see cref="Loaded"/>) from every assembly loaded in the process, read again when one is added (modules load late).
/// </summary>
public sealed class DisplayNodeRegistry
{
    private readonly Dictionary<string, DisplayNodeKind> _kinds = new(StringComparer.Ordinal);

    public static DisplayNodeRegistry Empty { get; } = new();

    public IReadOnlyCollection<DisplayNodeKind> Kinds => _kinds.Values;

    public DisplayNodeKind? Find(string kind) => _kinds.GetValueOrDefault(kind);

    public static DisplayNodeRegistry From(params Assembly[] assemblies)
    {
        var registry = new DisplayNodeRegistry();
        foreach (var assembly in assemblies) registry.Add(assembly);
        return registry;
    }

    private static readonly ConcurrentDictionary<Assembly, IReadOnlyList<DisplayNodeKind>> Scanned = new();
    private static DisplayNodeRegistry? _loaded;
    private static int _loadedCount;

    /// <summary>Every kind registered by an assembly loaded in the process (later registrations of a kind win).</summary>
    public static DisplayNodeRegistry Loaded
    {
        get
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            if (_loaded is { } cached && _loadedCount == assemblies.Length) return cached;
            var registry = From(assemblies);
            _loadedCount = assemblies.Length;
            return _loaded = registry;
        }
    }

    public DisplayNodeRegistry Add(Assembly assembly)
    {
        foreach (var kind in Scanned.GetOrAdd(assembly, Read)) _kinds[kind.Kind] = kind;
        return this;
    }

    private static IReadOnlyList<DisplayNodeKind> Read(Assembly assembly)
    {
        if (assembly.IsDynamic) return [];
        try
        {
            return [.. assembly.GetCustomAttributes<DisplayNodeAttribute>()
                .Where(a => !NodeKinds.BuiltIn.Contains(a.Kind) && typeof(IComponent).IsAssignableFrom(a.Component)
                    && (a.Amp is null || typeof(IComponent).IsAssignableFrom(a.Amp)))
                .Select(a => new DisplayNodeKind(a.Kind, a.Component, a.Amp, a.Accepts ?? [], a.Title, assembly.GetName().Name ?? ""))];
        }
        catch (Exception) when (assembly.ReflectionOnly is false)
        {
            return []; // an assembly whose attributes can't be read (a missing dependency) registers nothing
        }
    }
}
