using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;

/// <summary>The providers a tenant allows (keys) and the hosts its generic iframe entry accepts.</summary>
public sealed record EmbedRules(IReadOnlySet<string> Allowed, IReadOnlyList<string> IframeHosts)
{
    /// <summary>The host's defaults: the four social providers, no iframe hosts.</summary>
    public static EmbedRules Defaults { get; } = new(new HashSet<string>(EmbedProviders.Defaults, StringComparer.Ordinal), []);
}

/// <summary>
/// The request's tenant's embed rules (<see cref="EmbedOptions"/>): its own provider list when the settings have one
/// (<c>DynamicFields:Embeds:Tenants:{tenant}</c>), else the host's; unknown keys are ignored.
/// </summary>
public sealed class EmbedPolicy(IOptions<DynamicFieldsOptions> options, ITenantContext tenant)
{
    public EmbedRules Current => For(options.Value.Embeds, tenant.TenantId);

    public static EmbedRules For(EmbedOptions settings, string? tenantId)
    {
        var providers = tenantId is { Length: > 0 } id && settings.Tenants.TryGetValue(id, out var own) ? own : settings.Providers;
        var hosts = tenantId is { Length: > 0 } t && settings.TenantIframeHosts.TryGetValue(t, out var ownHosts) ? ownHosts : settings.IframeHosts;
        return new(
            new HashSet<string>(List(providers).Select(EmbedProviders.Find).OfType<EmbedProvider>().Select(p => p.Key), StringComparer.Ordinal),
            [.. List(hosts).Select(h => h.ToLowerInvariant()).Distinct(StringComparer.Ordinal)]);
    }

    private static IEnumerable<string> List(string? value) =>
        (value ?? "").Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
