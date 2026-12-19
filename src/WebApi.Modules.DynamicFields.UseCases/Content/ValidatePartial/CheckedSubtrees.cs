using System.Collections.Concurrent;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;

/// <summary>
/// The subtrees <c>POST /content/validate-partial</c> has checked, by tenant and <see cref="ContentHash"/>: the subtree
/// itself (so a stub can be restored) and, per engine and language, the issues of its root node's own values (paths from
/// <c>/content</c> and <c>/style</c>). A hash names its subtree's content exactly and a published field version never
/// changes, so an entry never goes stale; the least recently used leave first once <see cref="Capacity"/> is reached.
/// It belongs to the module (a singleton, never the host's cache), so it unloads with it, and one tenant's subtrees are
/// only found under that tenant's key. Thread-safe.
/// </summary>
public sealed class CheckedSubtrees(int capacity)
{
    /// <summary>The default number of nodes kept, all tenants together.</summary>
    public const int DefaultCapacity = 20_000;

    /// <summary>One checked subtree: its root node (children included), and its values' issues per engine and language.</summary>
    public sealed class Entry(ContentNode node)
    {
        public ContentNode Node { get; } = node;
        public ConcurrentDictionary<string, IReadOnlyList<ContentIssue>> Values { get; } = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<(string Tenant, string Hash), LinkedListNode<((string, string) Key, Entry Value)>> _entries = [];
    private readonly LinkedList<((string, string) Key, Entry Value)> _order = new();
    private readonly Lock _lock = new();

    /// <summary>The most nodes kept; 0 or less keeps none (every stub is then missing).</summary>
    public int Capacity { get; } = capacity;

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>The entry of a tenant's subtree, or null.</summary>
    public Entry? Find(string tenant, string hash)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue((tenant, hash), out var hit)) return null;
            _order.Remove(hit);
            _order.AddFirst(hit);
            return hit.Value.Value;
        }
    }

    /// <summary>
    /// The entry of a tenant's subtree, added when there is none. <paramref name="node"/> must hold values that outlive
    /// the request (<see cref="JsonElement.Clone"/>), and its children must be the nodes stored under their own hashes.
    /// </summary>
    public Entry Keep(string tenant, string hash, ContentNode node)
    {
        if (Capacity <= 0) return new Entry(node);
        lock (_lock)
        {
            if (_entries.TryGetValue((tenant, hash), out var hit))
            {
                _order.Remove(hit);
                _order.AddFirst(hit);
                return hit.Value.Value;
            }
            var entry = new Entry(node);
            _entries[(tenant, hash)] = _order.AddFirst(((tenant, hash), entry));
            while (_entries.Count > Capacity && _order.Last is { } oldest)
            {
                _order.RemoveLast();
                _entries.Remove(oldest.Value.Key);
            }
            return entry;
        }
    }
}
