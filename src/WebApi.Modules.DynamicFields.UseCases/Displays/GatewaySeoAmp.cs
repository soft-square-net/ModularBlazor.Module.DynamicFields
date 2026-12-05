using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// <see cref="ISeoAmpSource"/> over Module.Seo's site settings, <c>GET /api/seo/site/settings.json</c> (anonymous), through
/// the gateway (<c>DynamicFields:ApiBaseUrl</c>) with the request's tenant in <c>X-Tenant</c>. A 404 (the gateway has no
/// such route) or no gateway address means Module.Seo is absent; any other failure, or an answer without a boolean
/// <c>amp</c>, is <see cref="SeoAmpState.Failed"/>. Kept by <see cref="TenantAmp"/>, not here.
/// </summary>
public sealed class GatewaySeoAmp(IHttpClientFactory clients, ITenantContext tenant, IOptions<DynamicFieldsOptions> options) : ISeoAmpSource
{
    public const string ClientName = "dynamicfields-seo";
    public const string Path = "api/seo/site/settings.json";

    public async Task<SeoAmp> ReadAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(options.Value.ApiBaseUrl)) return SeoAmp.Absent;
        try
        {
            var http = clients.CreateClient(ClientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(new Uri(options.Value.ApiBaseUrl.TrimEnd('/') + "/"), Path));
            if (tenant.TenantId is { Length: > 0 } id) request.Headers.TryAddWithoutValidation(TenancyNames.Header, id);
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode is HttpStatusCode.NotFound) return SeoAmp.Absent;
            if (!response.IsSuccessStatusCode) return SeoAmp.Failed;
            using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return Read(json.RootElement);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or UriFormatException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return SeoAmp.Failed;
        }
    }

    /// <summary>The <c>amp</c> of a <c>SiteSettingsDto</c>; failed without a boolean <c>amp</c>.</summary>
    public static SeoAmp Read(JsonElement settings) =>
        settings.ValueKind == JsonValueKind.Object && settings.TryGetProperty("amp", out var amp)
        && amp.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? SeoAmp.Of(amp.GetBoolean())
            : SeoAmp.Failed;
}
