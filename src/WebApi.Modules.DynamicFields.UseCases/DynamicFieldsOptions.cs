namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases;

/// <summary>Module settings (section <c>DynamicFields</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class DynamicFieldsOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// What checks content: the schema engine (the fields' compiled JSON Schemas; the default), the legacy rules (the way
    /// back), or both, answering with the legacy rules and logging where they disagree.
    /// </summary>
    public ValidationEngine ValidationEngine { get; set; } = ValidationEngine.Schema;

    /// <summary>
    /// Where the host counts the compare engine's differences (<see cref="Content.Engine.EngineDifferenceJournal"/>), relative
    /// to the host's content root like its module catalog: one file for all tenants, kept across restarts. Empty: counted
    /// in memory only.
    /// </summary>
    public string EngineJournalPath { get; set; } = "App_Data/dynamicfields/engine-differences.json";

    /// <summary>
    /// How many compiled field versions the schema engine keeps across requests (per module load, all tenants together;
    /// least recently used leave first). 0 keeps none.
    /// </summary>
    public int SchemaCacheSize { get; set; } = Content.Engine.SchemaContentValidator.DefaultCacheSize;

    /// <summary>
    /// The most Search names a tenant's fields index (<c>x-index</c>), counting every published version: Search maps
    /// each name once per tenant index, so this keeps the mapping small. A field indexes at most 20 values itself.
    /// </summary>
    public int MaxIndexedNames { get; set; } = 200;

    /// <summary>
    /// How many fields' resolved displays <c>POST /displays/resolve</c> keeps (per module load, all tenants together;
    /// oldest leave first). 0 keeps none.
    /// </summary>
    public int DisplayCacheSize { get; set; } = 2000;

    /// <summary>
    /// How long a field's resolved displays are kept, in seconds. Publishing or deleting a display drops them at once on
    /// the instance that did it; this bounds how long another instance serves the old ones. 0 keeps none.
    /// </summary>
    public int DisplayCacheSeconds { get; set; } = 300;

    /// <summary>
    /// How many checked subtrees <c>POST /content/validate-partial</c> keeps, so a caller can send an unchanged one as its
    /// hash only (per module load, all tenants together; least recently used leave first). 0 keeps none: every stub is
    /// then missing, and callers send the whole tree.
    /// </summary>
    public int CheckedSubtreesSize { get; set; } = Content.ValidatePartial.CheckedSubtrees.DefaultCapacity;

    /// <summary>
    /// The gateway's internal address, where this module asks Module.Seo for the tenant's AMP setting
    /// (<c>{ApiBaseUrl}/api/seo/site/settings.json</c>): with AMP off, a display's AMP tree blocks neither saving nor
    /// publishing. Always over HTTP: modules never call each other in process. Empty: Module.Seo is not asked, and every
    /// tree is checked.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";

    /// <summary>The Embed kind: which providers are allowed (for the host and per tenant) and how oEmbed is asked.</summary>
    public EmbedOptions Embeds { get; set; } = new();
}

/// <summary>
/// The Embed kind's settings (section <c>DynamicFields:Embeds</c>). Provider lists are comma-separated keys:
/// <c>x</c>, <c>youtube</c>, <c>instagram</c>, <c>facebook</c>, <c>iframe</c>.
/// </summary>
public sealed class EmbedOptions
{
    /// <summary>The providers every tenant allows unless <see cref="Tenants"/> says otherwise. The generic <c>iframe</c> is off.</summary>
    public string Providers { get; set; } = "x,youtube,instagram,facebook";

    /// <summary>
    /// A tenant's own provider list, by tenant id (<c>DynamicFields:Embeds:Tenants:acme = youtube,x</c>), instead of
    /// <see cref="Providers"/>; empty: none at all.
    /// </summary>
    public Dictionary<string, string> Tenants { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The hosts the generic <c>iframe</c> entry accepts (a host and its subdomains), comma-separated; empty: none.</summary>
    public string IframeHosts { get; set; } = "";

    /// <summary>A tenant's own iframe hosts, by tenant id, instead of <see cref="IframeHosts"/>.</summary>
    public Dictionary<string, string> TenantIframeHosts { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>How long one oEmbed request may take, in seconds (1 to 30).</summary>
    public int OEmbedTimeoutSeconds { get; set; } = 5;

    /// <summary>How long an oEmbed answer is kept, in minutes (a failure: one minute); 0 keeps none.</summary>
    public int OEmbedCacheMinutes { get; set; } = 60;

    /// <summary>
    /// A Facebook app's access token (<c>app-id|client-token</c>): Instagram and Facebook answer oEmbed only with one.
    /// Empty: their previews have the provider and the address only.
    /// </summary>
    public string FacebookAccessToken { get; set; } = "";
}

/// <summary>The engines that check content (<see cref="DynamicFieldsOptions.ValidationEngine"/>).</summary>
public enum ValidationEngine
{
    Legacy,
    Schema,
    Compare
}
