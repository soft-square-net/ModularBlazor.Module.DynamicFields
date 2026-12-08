using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Catalog;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Catalog;

/// <summary>GET /catalog/schema-org: the schema.org types and properties the field builder offers, and the style presets.</summary>
public sealed class SchemaOrg : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapGet("/schema-org", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_GetSchemaOrgCatalog")
            .WithSummary("The curated schema.org types (with their properties and suggestions) and the style presets.");

    private static async Task<Results<Ok<SchemaOrgCatalogDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetSchemaOrgCatalogQuery(), ct)).ToOkResult();
}

/// <summary>GET /catalog/root-post-fields: the published root post fields (post kinds) with their static URLs.</summary>
public sealed class RootPostFields : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapGet("/root-post-fields", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListRootPostFields")
            .WithSummary("The published root post fields (the post kinds) by key, each with its URL prefix: the public route prefix of its posts.");

    private static async Task<Results<Ok<IReadOnlyList<RootPostFieldDto>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListRootPostFieldsQuery(), ct)).ToOkResult();
}

/// <summary>GET /catalog/index-names: the Search names the tenant's published fields index, for the builder's hints.</summary>
public sealed class IndexNames : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapGet("/index-names", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListIndexNames")
            .WithSummary("The Search names (x-index) of the newest published version of every field, each with its field, value, kind and type; and how many names the tenant uses of its cap.");

    private static async Task<Results<Ok<IndexNamesDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListIndexNamesQuery(), ct)).ToOkResult();
}

/// <summary>GET /catalog/starter-fields: the starter library, marked with the fields the tenant has already.</summary>
public sealed class StarterFields : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapGet("/starter-fields", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListStarterFields")
            .WithSummary("The starter library: ready-made blocks and posts; installed = the tenant has a field with that key.");

    private static async Task<Results<Ok<IReadOnlyList<StarterFieldDto>>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListStarterFieldsQuery(), ct)).ToOkResult();
}

/// <summary>POST /catalog/starter-fields/install: create and publish starter fields and the fields they contain.</summary>
public sealed class InstallStarterFields : IEndpoint
{
    /// <summary>The request body; no keys: the whole library.</summary>
    public sealed record StarterInstall(IReadOnlyList<string>? Keys);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapPost("/starter-fields/install", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_InstallStarterFields")
            .WithSummary("Install starter fields (none given: all) with their children, published as version 1; existing keys are skipped.");

    private static async Task<Results<Ok<StarterInstallReport>, ProblemHttpResult>> HandleAsync(StarterInstall request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new InstallStarterFieldsCommand(request.Keys), ct)).ToOkResult();
}

/// <summary>
/// POST /catalog/starter-fields/body-upgrade?dryRun=: give the tenant's starter post kinds a version holding one
/// <c>block.body</c> (installing the body's fields first); earlier versions stay. Run before Content's body migration.
/// </summary>
public sealed class UpgradeStarterPostsToBody : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapPost("/starter-fields/body-upgrade", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_UpgradeStarterPostsToBody")
            .WithSummary("Publish a new version of each starter post kind holding one block.body instead of blocks at its top; earlier versions stay. dryRun=true only reports.");

    private static async Task<Results<Ok<BodyUpgradeReport>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct, bool dryRun = false) =>
        (await sender.Send(new UpgradeStarterPostsToBodyCommand(dryRun), ct)).ToOkResult();
}

/// <summary>
/// GET /catalog/rich-results: Google's rich-result requirements per schema.org type (required and recommended
/// properties), the one table Module.Seo's rich-result rule reads. A type without its own entry takes its nearest
/// ancestor's.
/// </summary>
public sealed class RichResultTable : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder catalog) =>
        catalog.MapGet("/rich-results", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListRichResults")
            .WithSummary("Google's rich-result requirements per schema.org type: the required and recommended properties.");

    private static async Task<Results<Ok<IReadOnlyList<soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd.RichResultRequirement>>, ProblemHttpResult>> HandleAsync(
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd.ListRichResultsQuery(), ct)).ToOkResult();
}
