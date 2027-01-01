using System.Collections.Concurrent;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// What <c>POST /displays/resolve</c> needs of one field, loaded once: its published versions and its displays' published
/// revisions (newest first), and which revision serves each (display, field version) once worked out.
/// </summary>
public sealed class FieldDisplays(IReadOnlyDictionary<int, FieldSnapshot> versions, IReadOnlyDictionary<string, IReadOnlyList<DisplaySnapshot>> displays)
{
    private readonly ConcurrentDictionary<(string Display, int Version), DisplaySnapshot?> _serving = new();

    public IReadOnlyDictionary<int, FieldSnapshot> Versions { get; } = versions;
    public IReadOnlyDictionary<string, IReadOnlyList<DisplaySnapshot>> Displays { get; } = displays;
    public int LatestVersion { get; } = versions.Count == 0 ? 0 : versions.Keys.Max();

    /// <summary>
    /// The revision of display <paramref name="key"/> that serves field version <paramref name="version"/>: the newest that
    /// fits it (<see cref="DisplayRules.FitsVersion"/>); null: none does (the renderer uses the starter layout).
    /// </summary>
    public DisplaySnapshot? Serving(string key, int version) =>
        _serving.GetOrAdd((key, version), at =>
            Versions.TryGetValue(at.Version, out var field) && Displays.TryGetValue(at.Display, out var revisions)
                ? revisions.FirstOrDefault(r => DisplayRules.FitsVersion(r, field))
                : null);
}

/// <summary>
/// Resolved displays per tenant and field, shared by requests (one per module load: it unloads with the module).
/// Publishing or deleting a display here drops its field's entry at once; an entry also expires after
/// <see cref="Lifetime"/>, so a change made through another instance of the module shows within that time. Least
/// recently loaded entries leave first once <see cref="Capacity"/> is reached. Thread-safe.
/// </summary>
public sealed class DisplayCache(int capacity, TimeSpan lifetime, TimeProvider clock)
{
    private readonly Dictionary<(string Tenant, string Field), (FieldDisplays Entry, DateTimeOffset Until)> _entries = [];
    private readonly Lock _lock = new();

    public int Capacity { get; } = capacity;
    public TimeSpan Lifetime { get; } = lifetime;

    public int Count
    {
        get { lock (_lock) return _entries.Count; }
    }

    /// <summary>The entry of a field, or null when there is none, it expired or it lacks <paramref name="version"/>.</summary>
    public FieldDisplays? Find(string tenant, string field, int version)
    {
        lock (_lock)
        {
            if (!_entries.TryGetValue((tenant, field), out var hit)) return null;
            if (hit.Until <= clock.GetUtcNow() || (version > 0 && !hit.Entry.Versions.ContainsKey(version)))
            {
                _entries.Remove((tenant, field));
                return null;
            }
            return hit.Entry;
        }
    }

    public void Store(string tenant, string field, FieldDisplays entry)
    {
        if (Capacity <= 0 || Lifetime <= TimeSpan.Zero) return;
        lock (_lock)
        {
            _entries[(tenant, field)] = (entry, clock.GetUtcNow() + Lifetime);
            if (_entries.Count <= Capacity) return;
            foreach (var oldest in _entries.OrderBy(e => e.Value.Until).Take(_entries.Count - Capacity).Select(e => e.Key).ToList())
                _entries.Remove(oldest);
        }
    }

    /// <summary>Drops a field's entry (its displays changed).</summary>
    public void Forget(string tenant, string field)
    {
        lock (_lock) _entries.Remove((tenant, field));
    }
}
