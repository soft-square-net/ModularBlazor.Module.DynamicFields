using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.DynamicFields.Rendering.Logic;
using soft.square.net.ModularBlazor.Abstractions;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>What Storage says of a file an editor shows: its address (an img or video element sends no access token) and name.</summary>
public static class FileLinks
{
    private sealed record Link(string? Url, DateTimeOffset? ExpiresAt = null);

    /// <summary>A short-lived address of a file and when Storage stops answering it (null: not said).</summary>
    public sealed record Preview(string Url, DateTimeOffset? ExpiresAt);

    /// <summary>Storage's <c>GET items/{id}</c>: the item with its path and versions.</summary>
    private sealed record Details(Item? Item);

    private sealed record Item(string? Name, long? Size, string? ContentType);

    /// <summary>Storage's <c>GET items/{id}/image</c>: an image's size in pixels.</summary>
    private sealed record Image(int Width, int Height);

    /// <summary>
    /// What the rules about files ask of one: its name and size, and, with <paramref name="pixels"/>, an image's size in
    /// pixels. Null when Storage does not say (no Storage, no right, no such file): no rule is then applied here.
    /// </summary>
    public static async Task<FileFacts?> FactsAsync(IServiceProvider services, string fileId, bool pixels)
    {
        if (await DescribeAsync(services, fileId) is not { } file) return null;
        var image = pixels && file.ContentType?.StartsWith("image/", StringComparison.OrdinalIgnoreCase) == true
            ? (await GetAsync<Image>(services, $"api/storage/items/{Uri.EscapeDataString(fileId)}/image")).Body
            : null;
        return new(file.Name, file.Size, image?.Width, image?.Height);
    }

    /// <summary>Storage's short-lived address of a file the user may read; null without Storage or the right.</summary>
    public static async Task<string?> PreviewAsync(IServiceProvider services, string fileId) =>
        (await PreviewLinkAsync(services, fileId))?.Url;

    /// <summary>
    /// The same, with its expiry: a page that stays open for longer than Storage's link lifetime
    /// (<c>Storage:DownloadLinkLifetime</c>, 10 minutes by default) asks again before then (<see cref="RefreshIn"/>).
    /// </summary>
    public static async Task<Preview?> PreviewLinkAsync(IServiceProvider services, string fileId)
    {
        var (link, root) = await GetAsync<Link>(services, $"api/storage/items/{Uri.EscapeDataString(fileId)}/link?inline=true");
        if (link?.Url is not { Length: > 0 } url) return null;
        return new Preview(root is not null ? new Uri(root, url).ToString() : url, link.ExpiresAt);
    }

    /// <summary>How long before a link expires it is asked again.</summary>
    internal static readonly TimeSpan Margin = TimeSpan.FromMinutes(1);

    /// <summary>The least and most a link is kept, whatever its expiry says (the browser's clock may be off, the answer may carry none).</summary>
    internal static readonly TimeSpan Shortest = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan Longest = TimeSpan.FromMinutes(8);

    /// <summary>When to ask for a new link to a file shown now: shortly before <paramref name="expiresAt"/>, within <see cref="Shortest"/> and <see cref="Longest"/>.</summary>
    internal static TimeSpan RefreshIn(DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (expiresAt is not { } expires) return Longest;
        var left = expires - now - Margin;
        return left < Shortest ? Shortest : left > Longest ? Longest : left;
    }

    /// <summary>A saved file's name, size and type, to show it by; null without Storage, the right or such a file.</summary>
    public static async Task<PickedFile?> DescribeAsync(IServiceProvider services, string fileId)
    {
        var (details, _) = await GetAsync<Details>(services, $"api/storage/items/{Uri.EscapeDataString(fileId)}");
        return details?.Item is { Name.Length: > 0 } item ? new PickedFile(fileId, item.Name, item.Size, item.ContentType) : null;
    }

    private static async Task<(T? Body, Uri? Root)> GetAsync<T>(IServiceProvider services, string path) where T : class
    {
        if (services.GetService<IHttpClientFactory>() is not { } factory) return default;
        try
        {
            if (factory.CreateClient(HttpClientNames.WebApi) is not { } http) return default;
            using var response = await http.GetAsync(path);
            if (!response.IsSuccessStatusCode) return default;
            return (await response.Content.ReadFromJsonAsync<T>(), http.BaseAddress);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException or TaskCanceledException
                                  or AccessTokenNotAvailableException or InvalidOperationException)
        {
            return default;
        }
    }
}
