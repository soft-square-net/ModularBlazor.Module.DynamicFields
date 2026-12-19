using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Content;

/// <summary>
/// POST /content/rich-result: what a post lacks for its kind's Google rich result, from the JSON-LD this module builds
/// for it. 200 with <c>{ requirement, missing: [{ property, required, valueKey, valueLabel }], complete }</c>; 404 when
/// the root's field version is not published. Module.Seo's <c>rich-result-complete</c> rule reads it. Nothing is stored.
/// </summary>
public sealed class CheckRichResult : IEndpoint
{
    /// <summary>The request body. <c>root</c>: the post (its kind, values and contents as children, in reading order).</summary>
    public sealed record RichResultRequest(ContentNode Root);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder content) =>
        content.MapPost("/rich-result", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_CheckRichResult")
            .WithSummary("What a post lacks for its kind's Google rich result: the required and recommended schema.org properties its JSON-LD misses.");

    private static async Task<Results<Ok<RichResultReport>, ProblemHttpResult>> HandleAsync(RichResultRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new CheckRichResultQuery(body.Root), ct)).ToOkResult();
}
