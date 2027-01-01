using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Compare;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Create;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Delete;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.EditDraft;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Get;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.GetVersion;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.List;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Migration;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Publish;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Fields;

/// <summary>GET /fields?page=&amp;pageSize=&amp;search=&amp;canBeRoot=: one page of fields by key.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListFields")
            .WithSummary("One page of fields by key; canBeRoot=true lists the fields a post can be made of.");

    private static async Task<Results<Ok<FieldPage>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct,
        int page = 1, int pageSize = 20, string? search = null, bool? canBeRoot = null) =>
        (await sender.Send(new ListFieldsQuery(page, pageSize, search, canBeRoot), ct)).ToOkResult();
}

/// <summary>GET /fields/{key}: a field with its draft and its versions.</summary>
public sealed class Get : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_GetField");

    private static async Task<Results<Ok<FieldDetailDto>, ProblemHttpResult>> HandleAsync(string key, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetFieldQuery(key), ct)).ToOkResult();
}

/// <summary>GET /fields/{key}/versions/{number}: a published version (0: the newest), with its JSON Schemas.</summary>
public sealed class GetVersion : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}/versions/{number:int}", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_GetFieldVersion")
            .WithSummary("A published field version; number 0 is the newest.");

    private static async Task<Results<Ok<FieldVersionDto>, ProblemHttpResult>> HandleAsync(string key, int number, ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetFieldVersionQuery(key, number), ct)).ToOkResult();
}

/// <summary>GET /fields/{key}/compare?from=&amp;to=: what changed between two versions (or the draft), read-only.</summary>
public sealed class Compare : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}/compare", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CompareFieldVersions")
            .WithSummary("What changed from one field version to another: from and to are a version number, 'draft' or 'latest' (the default). " +
                "Each side carries its definition and its node schema; changes name values, widgets, x-index, validation and form modes.");

    private static async Task<Results<Ok<FieldComparisonDto>, ProblemHttpResult>> HandleAsync(string key, ISender sender, CancellationToken ct,
        string? from = null, string? to = null) =>
        (await sender.Send(new CompareFieldVersionsQuery(key, from, to), ct)).ToOkResult();
}

/// <summary>POST /fields: define a new field as a draft; 201 with the field.</summary>
public sealed class Create : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record NewField(string Key, FieldDraft Draft);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_CreateField");

    private static async Task<Results<Created<FieldDetailDto>, ProblemHttpResult>> HandleAsync(NewField request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateFieldCommand(request.Key, request.Draft), ct)).ToCreatedResult(field => $"fields/{field.Key}");
}

/// <summary>PUT /fields/{key}/draft: replace the draft; the body carries the version the caller read.</summary>
public sealed class EditDraft : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record DraftEdit(int Version, FieldDraft Draft);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPut("/{key}/draft", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_EditFieldDraft");

    private static async Task<Results<Ok<FieldDetailDto>, ProblemHttpResult>> HandleAsync(string key, DraftEdit edit, ISender sender, CancellationToken ct) =>
        (await sender.Send(new EditFieldDraftCommand(key, edit.Version, edit.Draft), ct)).ToOkResult();
}

/// <summary>POST /fields/{key}/publish: publish the draft as the next version, pinning its children.</summary>
public sealed class Publish : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record PublishRequest(int Version);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/publish", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_PublishField")
            .WithSummary("Publish the draft as the next version; each child is pinned to its newest published version.");

    private static async Task<Results<Ok<FieldVersionDto>, ProblemHttpResult>> HandleAsync(string key, PublishRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PublishFieldCommand(key, request.Version), ct)).ToOkResult();
}

/// <summary>DELETE /fields/{key}?version=: delete a field that was never published.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapDelete("/{key}", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Manage)
            .WithName("DynamicFields_DeleteField")
            .WithSummary("Delete a field that was never published.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(string key, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteFieldCommand(key, version), ct)).ToNoContentResult();
}

/// <summary>
/// POST /fields/{key}/migration/check?to=: a migration spec checked against the version it starts from and the one it
/// leads to (to: "draft", the default, or a published version's number). Errors and warnings at JSON Pointers into the spec.
/// </summary>
public sealed class CheckMigration : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/migration/check", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CheckFieldMigration")
            .WithSummary("Check a field-version migration spec: what it reads is there, what it writes is the new version's, written once, " +
                "nothing is left that the new version refuses, and every required value is filled. to is 'draft' (the default) or a version number.");

    private static async Task<Results<Ok<ContentReport>, ProblemHttpResult>> HandleAsync(string key, FieldMigrationSpec spec, ISender sender,
        CancellationToken ct, string? to = null) =>
        (await sender.Send(new CheckFieldMigrationQuery(key, spec, to), ct)).ToOkResult();
}

/// <summary>
/// POST /fields/{key}/migration/dry-run?to=: a migration spec tried on sample nodes (none: one made from the version it
/// starts from), each migrated with what changed and what the target version's checks say. Nothing is stored.
/// </summary>
public sealed class DryRunMigration : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/migration/dry-run", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_DryRunFieldMigration")
            .WithSummary("Try a field-version migration spec on sample nodes: the spec's check, and each sample migrated with its report " +
                "and the target version's checks of its values. Nothing is stored.");

    private static async Task<Results<Ok<MigrationDryRunReport>, ProblemHttpResult>> HandleAsync(string key, MigrationDryRun request, ISender sender,
        CancellationToken ct, string? to = null) =>
        (await sender.Send(new DryRunFieldMigrationQuery(key, request, to), ct)).ToOkResult();
}
