using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.SeoDefaults;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Content;

/// <summary>
/// POST /content/seo-defaults: a post's SEO title, description, share title, share description and social image with
/// its kind's defaults applied, each with where it came from (<c>post</c>, <c>default</c>, <c>fallback</c>, <c>none</c>),
/// the post value that replaces it and the template used; plus the unknown tokens of the kind's templates. 404 when the
/// root's field version is not published. Module.Seo's checks read it. Nothing is stored.
/// </summary>
public sealed class ResolveSeoDefaults : IEndpoint
{
    /// <summary>
    /// The request body. <c>root</c>: the post (values in <c>culture</c>, its contents as children). <c>siteName</c>: the
    /// publication's name in that language (<c>{site}</c>). <c>names</c>: the names of the concepts, terms and members it
    /// names, by id (<c>{section}</c>, <c>{author}</c>).
    /// </summary>
    public sealed record SeoDefaultsRequest(ContentNode Root, string? Culture = null, string? SiteName = null,
        IReadOnlyDictionary<string, string>? Names = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder content) =>
        content.MapPost("/seo-defaults", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ResolveSeoDefaults")
            .WithSummary("A post's search and sharing values with its kind's defaults (templates with tokens) applied, and where each came from.");

    private static async Task<Results<Ok<ResolvedSeo>, ProblemHttpResult>> HandleAsync(SeoDefaultsRequest body, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ResolveSeoDefaultsQuery(body.Root, body.Culture, body.SiteName, body.Names), ct)).ToOkResult();
}
