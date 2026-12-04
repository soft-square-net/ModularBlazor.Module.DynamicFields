namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases;

/// <summary>Module settings (section <c>DynamicFields</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class DynamicFieldsOptions
{
    /// <summary>The largest page a list or search returns.</summary>
    public int MaxPageSize { get; set; } = 100;

    /// <summary>
    /// What checks content: the legacy rules, the schema engine (the fields' compiled JSON Schemas), or both, answering
    /// with the legacy rules and logging where they disagree (the default until the schema engine takes over).
    /// </summary>
    public ValidationEngine ValidationEngine { get; set; } = ValidationEngine.Compare;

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
    /// The gateway's internal address, where this module asks Module.Seo for the tenant's AMP setting
    /// (<c>{ApiBaseUrl}/api/seo/site/settings.json</c>): with AMP off, a display's AMP tree blocks neither saving nor
    /// publishing. Always over HTTP: modules never call each other in process. Empty: Module.Seo is not asked, and every
    /// tree is checked.
    /// </summary>
    public string ApiBaseUrl { get; set; } = "http://localhost:5080";
}

/// <summary>The engines that check content (<see cref="DynamicFieldsOptions.ValidationEngine"/>).</summary>
public enum ValidationEngine
{
    Legacy,
    Schema,
    Compare
}
