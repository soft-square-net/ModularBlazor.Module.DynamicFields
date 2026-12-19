using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Packs;
using soft.square.net.WebApi.Modules.DynamicFields.Web.Configurations;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="DynamicFieldsRoutes"/>, mapped under <c>/api/dynamicfields</c>. Tenant data, schema "dynamicfields".
/// </summary>
public sealed class DynamicFieldsModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("dynamicfields", "DynamicFields", "0.1.0", "dynamicfields")
    {
        Description = "DynamicFields: reusable, versioned content fields (schema.org types, values, style tokens, allowed children) and validation of content trees made with them.",
        DefaultSettings = new Dictionary<string, string?>
        {
            ["DynamicFields:MaxPageSize"] = "100",
            // legacy, schema or compare (both: the legacy answer, differences logged).
            ["DynamicFields:ValidationEngine"] = "schema",
            // Where compare's differences are counted for the Host Modules hint (host content root; empty: memory only).
            ["DynamicFields:EngineJournalPath"] = "App_Data/dynamicfields/engine-differences.json",
            // Compiled field versions the schema engine keeps across requests (all tenants; 0: none).
            ["DynamicFields:SchemaCacheSize"] = "1000",
            // The most Search names (x-index) a tenant's fields use, every published version counted.
            ["DynamicFields:MaxIndexedNames"] = "200",
            // Fields whose resolved displays POST /displays/resolve keeps (all tenants; 0: none), and for how long.
            ["DynamicFields:DisplayCacheSize"] = "2000",
            ["DynamicFields:DisplayCacheSeconds"] = "300",
            // The gateway, where Module.Seo's AMP setting is read (AMP off: display AMP trees block nothing; empty: not asked).
            ["DynamicFields:ApiBaseUrl"] = "http://localhost:5080",
            // Embeds: the providers every tenant allows (x, youtube, instagram, facebook, iframe; a tenant's own list under
            // DynamicFields:Embeds:Tenants:{tenant}), the hosts the generic iframe accepts, and how oEmbed is asked.
            ["DynamicFields:Embeds:Providers"] = "x,youtube,instagram,facebook",
            ["DynamicFields:Embeds:IframeHosts"] = "",
            ["DynamicFields:Embeds:OEmbedTimeoutSeconds"] = "5",
            ["DynamicFields:Embeds:OEmbedCacheMinutes"] = "60",
            // Instagram and Facebook answer oEmbed only with an app token (app-id|client-token); empty: no metadata.
            ["DynamicFields:Embeds:FacebookAccessToken"] = ""
        },
        Permissions = DynamicFieldsPermissions.All,
        // Fields and displays in configuration packs.
        Providers = [new ModuleProvider(ProviderContracts.ConfigurationPack, FieldPackContributor.ModuleKey)]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
