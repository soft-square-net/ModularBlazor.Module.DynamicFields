using Microsoft.Extensions.DependencyInjection;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The address of a file an editor shows (a picture, a video, a poster), kept good for as long as the page is open.
/// Storage's link is short-lived (<c>Storage:DownloadLinkLifetime</c>, 10 minutes by default), so it is asked for again
/// shortly before it expires (<see cref="FileLinks.RefreshIn"/>), and once more when the browser fails to load it.
/// A public address (the picker gave one) never expires and is never renewed.
/// </summary>
/// <remarks>
/// One per address on show: <c>ImagePreview</c> has one, <c>AssetPreview</c> two (the video and its poster),
/// <c>VideoValue</c> one. The owner calls <see cref="StartAsync"/> when its file changes and disposes this with itself.
/// </remarks>
/// <param name="services">Where the HTTP client for Storage and the clock (<see cref="TimeProvider"/>) come from.</param>
/// <param name="dispatch">Runs work on the owner's renderer (a component's <c>InvokeAsync</c>): the clock's timer fires on another thread.</param>
/// <param name="renewed">Called after a timer asked again, with <see cref="Url"/> possibly new: the owner renders, or hands it to what plays it.</param>
/// <param name="hold">Asked when a renewal is due: true to leave the link alone for now (a video that is playing is not interrupted) and ask again later.</param>
internal sealed class RenewingLink(
    IServiceProvider services,
    Func<Func<Task>, Task> dispatch,
    Func<Task>? renewed = null,
    Func<Task<bool>>? hold = null) : IDisposable
{
    /// <summary>How soon a failed load may be answered by another ask (a link that fails at once is not asked for in a loop).</summary>
    internal static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(5);

    private int _generation;
    private string? _fileId;
    private DateTimeOffset _askedAt;
    private ITimer? _timer;
    private bool _disposed;

    /// <summary>The address to show now; null when there is none (yet, or the file is not one this user may read).</summary>
    public string? Url { get; private set; }

    /// <summary>The address is Storage's short-lived link (not a public one).</summary>
    public bool FromStorage { get; private set; }

    private TimeProvider Clock => services.GetService<TimeProvider>() ?? TimeProvider.System;

    /// <summary>Starts on a file: its public address when there is one, else a link of Storage's (none for what is not a file's id).</summary>
    public async Task StartAsync(string fileId, string? knownUrl)
    {
        var generation = ++_generation;
        _fileId = fileId;
        StopTimer();
        FromStorage = false;
        Url = knownUrl is { Length: > 0 } known ? known : null;
        if (Url is not null || !Guid.TryParse(fileId, out _)) return;
        await AskAsync(generation);
    }

    /// <summary>Drops the address (the placeholder shows).</summary>
    public void Clear() => Url = null;

    /// <summary>
    /// The browser could not load what <see cref="Url"/> points at: a link of Storage's is asked for again, unless it
    /// was asked for in the last few seconds. True when a new link was asked for (<see cref="Url"/> may be new).
    /// </summary>
    public async Task<bool> RenewAfterFailureAsync()
    {
        if (!FromStorage || _fileId is null || Clock.GetUtcNow() - _askedAt < RetryAfter) return false;
        await AskAsync(_generation);
        return true;
    }

    /// <summary>Asks Storage for a link and plans the next ask.</summary>
    private async Task AskAsync(int generation)
    {
        _askedAt = Clock.GetUtcNow();
        var link = await FileLinks.PreviewLinkAsync(services, _fileId!);
        if (generation != _generation || _disposed) return;
        StopTimer();
        if (link is null)
        {
            // No answer: a link on show stays until it fails, and is asked for again soon; a first one is none.
            if (!FromStorage) Url = null;
            else Plan(generation, FileLinks.Shortest);
            return;
        }
        Url = link.Url;
        FromStorage = true;
        Plan(generation, FileLinks.RefreshIn(link.ExpiresAt, Clock.GetUtcNow()));
    }

    private void Plan(int generation, TimeSpan wait) =>
        _timer = Clock.CreateTimer(_ => _ = dispatch(() => DueAsync(generation)), null, wait, Timeout.InfiniteTimeSpan);

    private async Task DueAsync(int generation)
    {
        if (generation != _generation || _disposed) return;
        if (hold is not null && await hold())
        {
            if (generation == _generation && !_disposed) Plan(generation, FileLinks.Shortest);
            return;
        }
        await AskAsync(generation);
        if (generation == _generation && !_disposed && renewed is not null) await renewed();
    }

    private void StopTimer()
    {
        _timer?.Dispose();
        _timer = null;
    }

    public void Dispose()
    {
        _disposed = true;
        StopTimer();
    }
}
