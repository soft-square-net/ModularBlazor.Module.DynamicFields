using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Displays;

/// <summary>GET /fields/{key}/displays: the field's displays (published revision, what it fits, draft flag).</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}/displays", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ListDisplays")
            .WithSummary("A field's displays; fitsLatestVersion false marks one to fix for the field's newest version.");

    private static async Task<Results<Ok<IReadOnlyList<DisplaySummaryDto>>, ProblemHttpResult>> HandleAsync(string key, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ListDisplaysQuery(key), ct)).ToOkResult();
}

/// <summary>GET /fields/{key}/displays/{display}?revision=&amp;draft=: one display (the newest revision by default).</summary>
public sealed class Get : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}/displays/{display}", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_GetDisplay")
            .WithSummary("One display: draft=true for its draft, revision=N for a published revision, else the newest revision.");

    private static async Task<Results<Ok<DisplayDetailDto>, ProblemHttpResult>> HandleAsync(string key, string display, ISender sender,
        CancellationToken ct, int? revision = null, bool draft = false) =>
        (await sender.Send(new GetDisplayQuery(key, display, revision, draft), ct)).ToOkResult();
}

/// <summary>GET /fields/{key}/displays/{display}/compare?from=&amp;to=: what changed between two revisions (or the draft), read-only.</summary>
public sealed class Compare : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapGet("/{key}/displays/{display}/compare", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CompareDisplayRevisions")
            .WithSummary("What changed from one display revision to another: from and to are a revision number, 'draft' or 'latest' (the default). " +
                "Nodes are matched by id per device tree.");

    private static async Task<Results<Ok<DisplayComparisonDto>, ProblemHttpResult>> HandleAsync(string key, string display, ISender sender,
        CancellationToken ct, string? from = null, string? to = null) =>
        (await sender.Send(new CompareDisplayRevisionsQuery(key, display, from, to), ct)).ToOkResult();
}

/// <summary>PUT /fields/{key}/displays/{display}/draft: save the draft (version 0 creates the display); checked.</summary>
public sealed class SaveDraft : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record DraftSave(int Version, DisplayDraft Draft);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPut("/{key}/displays/{display}/draft", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Displays)
            .WithName("DynamicFields_SaveDisplayDraft")
            .WithSummary("Save a display's draft, checked against the field versions it fits; unknown custom kinds come back as warnings.");

    private static async Task<Results<Ok<DisplayDetailDto>, ProblemHttpResult>> HandleAsync(string key, string display, DraftSave save,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new SaveDisplayDraftCommand(key, display, save.Version, save.Draft), ct)).ToOkResult();
}

/// <summary>
/// POST /fields/{key}/displays: create a new display as a draft (the template library's "save the current look as a
/// template"). Needs <c>dynamicfields.displays.draft</c> or <c>dynamicfields.displays</c> (checked by the use case, since
/// either will do); never changes an existing display, never publishes. 201 with the draft and its key.
/// </summary>
public sealed class CreateDraft : IEndpoint
{
    /// <summary>The request body: the key (null: made from the English title) and the draft.</summary>
    public sealed record DraftCreate(string? Key, DisplayDraft Draft);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/displays", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CreateDisplayDraft")
            .WithSummary("Create a new display as a draft (needs dynamicfields.displays.draft or dynamicfields.displays); " +
                "it never changes an existing display or publishes. Without a key, one is made from the English title.");

    private static async Task<Results<Created<DisplayDetailDto>, ProblemHttpResult>> HandleAsync(string key, DraftCreate create,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new CreateDisplayDraftCommand(key, create.Key, create.Draft), ct))
        .ToCreatedResult(d => $"/api/dynamicfields/fields/{Uri.EscapeDataString(d.Field)}/displays/{Uri.EscapeDataString(d.Key)}?draft=true");
}

/// <summary>
/// POST /fields/{key}/displays/{display}/check?publishing=: check a draft (the body) against the field's versions
/// without saving it. 200 with the errors and warnings either way; publishing=true checks as publishing does (the page
/// roles of <c>full</c> and <c>full-…</c> displays are errors). Saves nothing, so reading the field is enough.
/// </summary>
public sealed class CheckDraft : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/displays/{display}/check", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CheckDisplayDraft")
            .WithSummary("Check a display draft without saving it (a dry run of the draft save, or of publishing with publishing=true).");

    private static async Task<Results<Ok<DisplayCheckDto>, ProblemHttpResult>> HandleAsync(string key, string display, DisplayDraft? draft,
        ISender sender, CancellationToken ct, bool publishing = false) =>
        (await sender.Send(new CheckDisplayDraftQuery(key, display, draft, publishing), ct)).ToOkResult();
}

/// <summary>POST /fields/{key}/displays/{display}/publish: publish the draft as a new revision (no review).</summary>
public sealed class Publish : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record PublishRequest(int Version);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapPost("/{key}/displays/{display}/publish", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Displays)
            .WithName("DynamicFields_PublishDisplay")
            .WithSummary("Publish a display's draft as its next revision; it applies everywhere at once.");

    private static async Task<Results<Ok<DisplayDetailDto>, ProblemHttpResult>> HandleAsync(string key, string display, PublishRequest request,
        ISender sender, CancellationToken ct) =>
        (await sender.Send(new PublishDisplayCommand(key, display, request.Version), ct)).ToOkResult();
}

/// <summary>DELETE /fields/{key}/displays/{display}?version=: remove a display, its draft and its revisions.</summary>
public sealed class Delete : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder fields) =>
        fields.MapDelete("/{key}/displays/{display}", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Displays)
            .WithName("DynamicFields_DeleteDisplay")
            .WithSummary("Remove a display; renderers fall back to the field's other displays or its starter layout.");

    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(string key, string display, int version, ISender sender, CancellationToken ct) =>
        (await sender.Send(new DeleteDisplayCommand(key, display, version), ct)).ToNoContentResult();
}

/// <summary>
/// POST /displays/resolve?displays=draft: many displays at once, by (field, version, display), for renderers and caches.
/// <c>displays=draft</c> (or <c>"displays": "draft"</c> in the body) returns the display drafts where they fit, for
/// callers with <c>dynamicfields.displays</c> only (403 otherwise); such answers carry <c>Cache-Control: no-store</c>.
/// </summary>
public sealed class Resolve : IEndpoint
{
    /// <summary>The request body; <paramref name="Displays"/> as the query's <c>displays</c> (the query wins).</summary>
    public sealed record ResolveRequest(IReadOnlyList<DisplayRequest> Items, string? Displays = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder displays) =>
        displays.MapPost("/resolve", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ResolveDisplays")
            .WithSummary("The displays serving each (field, version, display); none: the renderer uses the field's starter layout. " +
                "displays=draft: the drafts where they fit (needs dynamicfields.displays; never cached).");

    private static async Task<Results<Ok<IReadOnlyList<ResolvedRequest>>, ProblemHttpResult>> HandleAsync(ResolveRequest request,
        HttpContext http, ISender sender, CancellationToken ct, string? displays = null)
    {
        var query = new ResolveDisplaysQuery(request.Items ?? [], displays ?? request.Displays);
        if (query.WantsDrafts) http.Response.Headers.CacheControl = "no-store";
        return (await sender.Send(query, ct)).ToOkResult();
    }
}
