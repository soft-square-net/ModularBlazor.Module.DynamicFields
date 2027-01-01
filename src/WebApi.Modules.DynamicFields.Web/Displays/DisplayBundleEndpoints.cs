using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Displays;

/// <summary>POST /displays/export: the named displays and the child displays they use, as a portable bundle.</summary>
public sealed class Export : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record ExportRequest(IReadOnlyList<DisplayRef> Items);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder displays) =>
        displays.MapPost("/export", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ExportDisplays")
            .WithSummary("The displays named by field and key, with the child displays they use, as a 'dynamicfields.displays' bundle " +
                "(published revisions; a draft-only display needs dynamicfields.displays).");

    private static async Task<Results<Ok<DisplayExport>, ProblemHttpResult>> HandleAsync(ExportRequest request, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ExportDisplaysQuery(request.Items ?? []), ct)).ToOkResult();
}

/// <summary>POST /displays/import: a bundle's displays, planned (dryRun) or saved all at once.</summary>
public sealed class Import : IEndpoint
{
    /// <summary>The request body.</summary>
    public sealed record ImportRequest(DisplayBundle Bundle, bool DryRun = false, IReadOnlyList<DisplayRef>? Replace = null,
        IReadOnlyList<ExpectedDisplay>? Expected = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder displays) =>
        displays.MapPost("/import", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Displays)
            .WithName("DynamicFields_ImportDisplays")
            .WithSummary("Import a display bundle in one save: new keys are created (published when the file's were), colliding ones " +
                "are kept unless named in 'replace' (then saved as drafts). dryRun only reports.");

    /// <param name="amp">false when the tenant's AMP is off (Module.Seo's setting): the AMP tree's problems are warnings.</param>
    private static async Task<Results<Ok<DisplayImportResult>, ProblemHttpResult>> HandleAsync(ImportRequest request, ISender sender,
        CancellationToken ct, bool? amp = null) =>
        (await sender.Send(new ImportDisplaysCommand(request.Bundle, request.DryRun, request.Replace, request.Expected, amp != false), ct))
            .ToOkResult();
}
