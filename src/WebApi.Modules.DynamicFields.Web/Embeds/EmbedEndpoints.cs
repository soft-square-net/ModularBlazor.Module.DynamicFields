using soft.square.net.DynamicFields.Contracts.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Embeds;

/// <summary>GET /embeds/settings: the providers an Embed value may come from, which the tenant allows, and the iframe hosts.</summary>
public sealed class GetEmbedSettings : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder embeds) =>
        embeds.MapGet("/settings", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_GetEmbedSettings")
            .WithSummary("The embed providers (X, YouTube, Instagram, Facebook video, a generic iframe), whether the tenant allows each, and the hosts the iframe entry accepts.");

    private static async Task<Results<Ok<EmbedSettingsDto>, ProblemHttpResult>> HandleAsync(ISender sender, CancellationToken ct) =>
        (await sender.Send(new GetEmbedSettingsQuery(), ct)).ToOkResult();
}

/// <summary>
/// GET /embeds/preview?url=: what an embed address is (provider, item, whether the tenant allows it, the player's address)
/// and the provider's oEmbed text (title, author, thumbnail), asked server-side with a timeout and kept a while. Never
/// the provider's HTML.
/// </summary>
public sealed class PreviewEmbed : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder embeds) =>
        embeds.MapGet("/preview", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_PreviewEmbed")
            .WithSummary("What an embed address is: its provider and item, whether the tenant allows it, the player's address, and the provider's oEmbed title, author and thumbnail (plain text; cached).");

    private static async Task<Results<Ok<EmbedPreview>, ProblemHttpResult>> HandleAsync(string? url, ISender sender, CancellationToken ct) =>
        (await sender.Send(new PreviewEmbedQuery(url), ct)).ToOkResult();
}
