namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// What identifies a compiled schema across requests: the tenant, the field, its published version and the dialect it
/// compiled to. A published version never changes and a published field is never deleted, so an entry never goes stale.
/// </summary>
public readonly record struct SchemaKey(string Tenant, string Field, int Version, string Dialect);

/// <summary>
/// A bounded cache of compiled schemas shared by requests: least recently used entries leave first once
/// <see cref="Capacity"/> is reached. It belongs to one engine instance (never a static or the host's cache), so it
/// unloads with the module and one tenant's schemas are only found under that tenant's key. Thread-safe.
/// </summary>
public sealed class SchemaCache<T>(int capacity) where T : class
{
    private readonly Dictionary<SchemaKey, LinkedListNode<(SchemaKey Key, T Value)>> _entries = [];
    private readonly LinkedList<(SchemaKey Key, T Value)> _order = new();
    private readonly Lock _lock = new();

    /// <summary>The most entries kept; 0 or less keeps none (every check compiles again).</summary>
    public int Capacity { get; } = capacity;

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>The entry for <paramref name="key"/>, made by <paramref name="make"/> when there is none.</summary>
    public T GetOrAdd(SchemaKey key, Func<T> make)
    {
        lock (_lock)
            if (_entries.TryGetValue(key, out var hit))
            {
                _order.Remove(hit);
                _order.AddFirst(hit);
                return hit.Value.Value;
            }

        // Built outside the lock: two requests may build the same schema once each; the first one stored wins.
        var value = make();
        if (Capacity <= 0) return value;
        lock (_lock)
        {
            if (_entries.TryGetValue(key, out var raced)) return raced.Value.Value;
            _entries[key] = _order.AddFirst((key, value));
            while (_entries.Count > Capacity && _order.Last is { } oldest)
            {
                _order.RemoveLast();
                _entries.Remove(oldest.Value.Key);
            }
            return value;
        }
    }

    public bool Contains(SchemaKey key)
    {
        lock (_lock) return _entries.ContainsKey(key);
    }
}
