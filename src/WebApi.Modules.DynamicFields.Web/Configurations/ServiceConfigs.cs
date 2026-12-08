using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Packs;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, any
    /// services the use cases share, and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<DynamicFieldsOptions>(settings.GetSection("DynamicFields"));
        services.AddInfrastructureServices();

        // Services shared by several use cases go here (AddScoped<...>()); handlers themselves need no registration.
        // The content check: one per module load (it holds the schema engine's dialect).
        services.AddSingleton<IContentValidator, ContentValidator>();
        // Compare's differences, counted host-wide for the Host Modules hint (a file under the host's content root).
        services.AddSingleton(sp =>
        {
            var path = sp.GetRequiredService<IOptions<DynamicFieldsOptions>>().Value.EngineJournalPath;
            var root = sp.GetService<IHostEnvironment>()?.ContentRootPath ?? Directory.GetCurrentDirectory();
            return new EngineDifferenceJournal(string.IsNullOrWhiteSpace(path) ? null : Path.GetFullPath(path, root),
                sp.GetService<TimeProvider>() ?? TimeProvider.System,
                sp.GetRequiredService<ILoggerFactory>().CreateLogger("soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content"));
        });
        // POST /content/validate-partial's checked subtrees (one per module load, all tenants, keyed by tenant).
        services.AddSingleton(sp => new CheckedSubtrees(sp.GetRequiredService<IOptions<DynamicFieldsOptions>>().Value.CheckedSubtreesSize));
        // The startup line about the engine (a warning while on compare), once per module load.
        services.AddHostedService<EngineStartupNotice>();
        // Displays: the resolve cache (one per module load, all tenants, keyed by tenant) and the outbox events.
        services.AddSingleton(sp =>
        {
            var options = sp.GetRequiredService<IOptions<DynamicFieldsOptions>>().Value;
            return new DisplayCache(options.DisplayCacheSize, TimeSpan.FromSeconds(options.DisplayCacheSeconds),
                sp.GetService<TimeProvider>() ?? TimeProvider.System);
        });
        services.AddScoped<DisplayEvents>(); // dynamicfields.display-published.v1, into the outbox
        // The tenant's AMP setting (Module.Seo's site settings, through the gateway), kept per tenant for every request.
        services.AddHttpClient(GatewaySeoAmp.ClientName, client => client.Timeout = TimeSpan.FromSeconds(5));
        services.AddScoped<ISeoAmpSource, GatewaySeoAmp>();
        services.AddSingleton<TenantAmpCache>();
        services.AddScoped<TenantAmp>();

        // Embeds: the tenant's providers, and oEmbed previews asked of the providers with a timeout, kept a while (all
        // tenants share an item's oEmbed text; the tenant's rules are applied on every request).
        services.AddMemoryCache(o => o.SizeLimit = 5000);
        services.AddHttpClient(OEmbedPreviews.ClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DynamicFields-oEmbed/1.0");
        });
        services.AddScoped<EmbedPolicy>();
        services.AddSingleton<OEmbedPreviews>();

        // Configuration packs: this module's fields and displays (the manifest declares the provider).
        services.AddScoped<IConfigurationPackContributor, FieldPackContributor>();

        services.AddMediatorSourceGen();
        return services;
    }
}
