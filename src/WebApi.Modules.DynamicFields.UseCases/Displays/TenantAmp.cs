using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>What Module.Seo answered for the tenant's site settings.</summary>
public enum SeoAmpState
{
    /// <summary>Module.Seo answered with a boolean <c>amp</c>.</summary>
    Answered,

    /// <summary>Module.Seo is not installed or not active for the tenant (the gateway has no such route), or no gateway is set.</summary>
    Absent,

    /// <summary>Module.Seo is there but did not answer (down, an error, an answer without <c>amp</c>).</summary>
    Failed
}

/// <summary>Module.Seo's answer: <see cref="Amp"/> is its own only when <see cref="State"/> is <see cref="SeoAmpState.Answered"/>.</summary>
public sealed record SeoAmp(SeoAmpState State, bool Amp = true)
{
    public static readonly SeoAmp Absent = new(SeoAmpState.Absent);
    public static readonly SeoAmp Failed = new(SeoAmpState.Failed);
    public static SeoAmp Of(bool amp) => new(SeoAmpState.Answered, amp);
}

/// <summary>
/// Reads the <c>amp</c> of Module.Seo's site settings (<c>GET /api/seo/site/settings.json</c>, anonymous, the tenant from
/// <c>X-Tenant</c>) for the request's tenant. Over HTTP through the gateway: modules never call each other in process.
/// </summary>
public interface ISeoAmpSource
{
    Task<SeoAmp> ReadAsync(CancellationToken ct);
}

/// <summary>What <see cref="TenantAmp"/> keeps per tenant (a singleton, all tenants): the last answer and until when it is used.</summary>
public sealed class TenantAmpCache
{
    /// <param name="Amp">AMP as Module.Seo said; null when it is absent or never answered.</param>
    public sealed record Entry(bool? Amp, DateTimeOffset FreshUntil);

    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    public Entry? Get(string tenant) => _entries.GetValueOrDefault(tenant);

    public void Set(string tenant, Entry entry) => _entries[tenant] = entry;
}

/// <summary>
/// Whether the tenant uses AMP, for checking a display's draft: Module.Seo's publication profile (its site settings'
/// <c>amp</c>), the setting the editors (the field builder's Displays tab, ContentDesigner's studio) follow. Off, the AMP
/// tree blocks neither saving nor publishing (<see cref="Core.DisplayAggregate.DisplayRules.Check"/> with <c>amp: false</c>).
/// Without Module.Seo, or when it never answered, AMP counts as on: every tree is checked, as before the setting existed.
/// When it doesn't answer, the last value it gave. Kept <see cref="Lifetime"/>; asked again <see cref="RetryAfter"/> after
/// a failure.
/// </summary>
public sealed class TenantAmp(ISeoAmpSource seo, TenantAmpCache cache, TimeProvider clock, ILoggerFactory loggers)
{
    /// <summary>How long an answer is used without asking again (as long as Module.Seo lets caches keep it).</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>How long after Module.Seo did not answer it is asked again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(10);

    /// <summary>AMP when Module.Seo is not there, or never answered: on (the AMP tree is checked, as it always was).</summary>
    public const bool WithoutSeo = true;

    // Not ILogger<T>: a module type's logger would be cached by the host's container and keep the module from unloading.
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays");

    public async Task<bool> OnAsync(string? tenant, CancellationToken ct)
    {
        var key = tenant ?? "";
        var now = clock.GetUtcNow();
        var kept = cache.Get(key);
        if (kept is not null && kept.FreshUntil > now) return kept.Amp ?? WithoutSeo;

        var answer = await seo.ReadAsync(ct);
        switch (answer.State)
        {
            case SeoAmpState.Answered:
                cache.Set(key, new TenantAmpCache.Entry(answer.Amp, now + Lifetime));
                return answer.Amp;
            case SeoAmpState.Absent:
                cache.Set(key, new TenantAmpCache.Entry(null, now + Lifetime));
                return WithoutSeo;
            default:
                if (kept?.Amp is { } last)
                {
                    _log.LogDebug("Module.Seo did not answer for tenant {Tenant}'s settings; AMP stays {Amp}", tenant, last ? "on" : "off");
                    cache.Set(key, kept with { FreshUntil = now + RetryAfter });
                    return last;
                }
                _log.LogInformation("Module.Seo did not answer for tenant {Tenant}'s settings; display AMP trees are checked until it does", tenant);
                cache.Set(key, new TenantAmpCache.Entry(null, now + RetryAfter));
                return WithoutSeo;
        }
    }
}
