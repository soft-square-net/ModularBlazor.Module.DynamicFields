using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// How many times the two engines disagreed (<see cref="ValidationEngine.Compare"/>), per day, and when they last did:
/// what the Host Modules hint shows and what decides when legacy and compare can go (no difference for
/// <see cref="WindowDays"/> days on any host). Host-wide, like the host's own module catalog: one small JSON file
/// (<see cref="DynamicFieldsOptions.EngineJournalPath"/>) for all tenants, kept across restarts and module reloads; no
/// path: kept in memory only. Days older than <see cref="KeepDays"/> are dropped. Never throws: a file it cannot read
/// or write is logged and the journal goes on in memory.
/// </summary>
public sealed class EngineDifferenceJournal : IDisposable
{
    /// <summary>The window the hint counts and the removal rule uses.</summary>
    public const int WindowDays = 30;

    /// <summary>Days kept in the file.</summary>
    public const int KeepDays = 90;

    /// <summary>The file is written at most this often while differences come in (and when the module unloads).</summary>
    public static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(30);

    private readonly string? _path;
    private readonly TimeProvider _clock;
    private readonly ILogger? _log;
    private readonly Lock _gate = new();
    private State _state;
    private DateTimeOffset _savedAt = DateTimeOffset.MinValue;
    private bool _dirty;

    public EngineDifferenceJournal(string? path, TimeProvider? clock = null, ILogger? log = null)
    {
        _path = string.IsNullOrWhiteSpace(path) ? null : path;
        _clock = clock ?? TimeProvider.System;
        _log = log;
        _state = Load() ?? new State { Since = _clock.GetUtcNow() };
    }

    /// <summary>Counts one disagreement, now.</summary>
    public void Record()
    {
        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var day = Day(now);
            _state.Days[day] = _state.Days.GetValueOrDefault(day) + 1;
            _state.Last = now;
            _dirty = true;
            if (now - _savedAt >= SaveInterval) SaveLocked(now);
        }
    }

    /// <summary>The differences in the last <paramref name="days"/> days (today included), the last one, and since when it counts.</summary>
    public EngineDifferenceSummary Summary(int days = WindowDays)
    {
        lock (_gate)
        {
            var from = Day(_clock.GetUtcNow().AddDays(-(days - 1)));
            var count = _state.Days.Where(d => string.CompareOrdinal(d.Key, from) >= 0).Sum(d => d.Value);
            return new EngineDifferenceSummary(count, days, _state.Last, _state.Since);
        }
    }

    /// <summary>Writes what is not written yet.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (_dirty) SaveLocked(_clock.GetUtcNow());
        }
    }

    public void Dispose() => Flush();

    private static string Day(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private State? Load()
    {
        if (_path is null || !File.Exists(_path)) return null;
        try
        {
            var state = JsonSerializer.Deserialize(File.ReadAllText(_path), JournalJson.Default.State);
            if (state is null) return null;
            state.Days = new SortedDictionary<string, int>(state.Days ?? new SortedDictionary<string, int>(), StringComparer.Ordinal);
            return state;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _log?.LogWarning(e, "The engine difference journal {Path} could not be read; counting starts again", _path);
            return null;
        }
    }

    private void SaveLocked(DateTimeOffset now)
    {
        var oldest = Day(now.AddDays(-KeepDays));
        foreach (var old in _state.Days.Keys.Where(k => string.CompareOrdinal(k, oldest) < 0).ToList()) _state.Days.Remove(old);
        _dirty = false;
        _savedAt = now;
        if (_path is null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_state, JournalJson.Default.State));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log?.LogWarning(e, "The engine difference journal {Path} could not be written", _path);
        }
    }

    internal sealed class State
    {
        public DateTimeOffset Since { get; set; }
        public DateTimeOffset? Last { get; set; }
        public SortedDictionary<string, int> Days { get; set; } = new(StringComparer.Ordinal);
    }
}

/// <summary>What <see cref="EngineDifferenceJournal.Summary"/> answers.</summary>
/// <param name="Count">Disagreements in the window.</param>
/// <param name="Days">The window, in days (today included).</param>
/// <param name="Last">The last disagreement ever counted (null: none).</param>
/// <param name="Since">When counting started on this host.</param>
public sealed record EngineDifferenceSummary(int Count, int Days, DateTimeOffset? Last, DateTimeOffset Since);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(EngineDifferenceJournal.State))]
internal sealed partial class JournalJson : JsonSerializerContext;
