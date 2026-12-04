using System.Net.Http.Json;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Client;
using RM = soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.Module.DynamicFields.Displays;

/// <summary>
/// Whether the tenant publishes AMP pages: Module.Seo's publication profile, as its public site settings give it
/// (<c>GET /api/seo/site/settings.json</c>, anonymous, the tenant from the host or <c>X-Tenant</c>). An interface so tests
/// need no Module.Seo. The same reading as ContentDesigner's studio (its AMP view), so both editors agree.
/// </summary>
public interface ITenantAmp
{
    /// <summary>true or false as Module.Seo says; null when it can't say (not installed, unreachable, an odd answer).</summary>
    Task<bool?> AmpAsync(CancellationToken ct = default);
}

/// <summary>
/// <see cref="ITenantAmp"/> over Module.Seo's site settings, from the browser through the gateway. Any failure answers null,
/// and the Displays tab then keeps offering the AMP tree (the behaviour before Module.Seo had the setting).
/// </summary>
public sealed class HttpTenantAmp(HttpClient http, string? tenant = null) : ITenantAmp
{
    public const string Path = "api/seo/site/settings.json";

    private sealed record Wire(bool? Amp);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<bool?> AmpAsync(CancellationToken ct = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Path);
            if (tenant is { Length: > 0 }) request.Headers.TryAddWithoutValidation("X-Tenant", tenant);
            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode) return null;
            return (await response.Content.ReadFromJsonAsync<Wire>(Json, ct))?.Amp;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException or InvalidOperationException
                                       || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return null;
        }
    }
}

/// <summary>
/// What the Displays tab does with the tenant's AMP setting. Offered (on, or Module.Seo can't say): every device tree, as
/// before. Off: the device switcher has no AMP, the AMP tree's problems are not shown, and saving and publishing tell the
/// API (<c>?amp=false</c>) so they don't block on the AMP tree. The AMP tree itself stays in the draft, sent and stored as
/// it is.
/// </summary>
public static class AmpTrees
{
    /// <summary>Whether to offer the AMP tree for Module.Seo's answer: yes unless it said off.</summary>
    public static bool Offered(bool? amp) => amp != false;

    /// <summary>Reads the setting; without a reader (no HTTP client) the AMP tree is offered.</summary>
    public static async Task<bool> OfferedAsync(ITenantAmp? amp, CancellationToken ct = default) =>
        amp is null || Offered(await amp.AmpAsync(ct));

    /// <summary>The devices the switcher offers.</summary>
    public static IEnumerable<RM.Device> Devices(bool offered) =>
        offered ? DisplayEditor.Devices : DisplayEditor.Devices.Where(d => d != RM.Device.Amp);

    /// <summary>The issues to show: without the AMP tree's while it is not offered.</summary>
    public static IReadOnlyList<DisplayIssue> Shown(IReadOnlyList<DisplayIssue> issues, bool offered) =>
        offered ? issues : [.. issues.Where(i => DisplayEditor.DeviceOf(i.Path) != RM.Device.Amp)];

    /// <summary>The <c>amp</c> to send with a save or publish: false while not offered, else nothing (the API's default).</summary>
    public static bool? Request(bool offered) => offered ? null : false;
}
