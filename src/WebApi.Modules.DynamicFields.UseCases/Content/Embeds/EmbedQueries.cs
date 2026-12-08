using soft.square.net.DynamicFields.Contracts.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;

/// <summary>The tenant's embed settings: every provider, whether it is allowed, and the iframe hosts.</summary>
public sealed record GetEmbedSettingsQuery : IQuery<Result<EmbedSettingsDto>>;

public sealed class GetEmbedSettingsHandler(EmbedPolicy policy) : IQueryHandler<GetEmbedSettingsQuery, Result<EmbedSettingsDto>>
{
    public ValueTask<Result<EmbedSettingsDto>> Handle(GetEmbedSettingsQuery query, CancellationToken ct)
    {
        var rules = policy.Current;
        return ValueTask.FromResult(Result<EmbedSettingsDto>.Success(new EmbedSettingsDto(
            [.. EmbedProviders.All.Select(p => new EmbedProviderInfo(p.Key, p.Name, rules.Allowed.Contains(p.Key), p.AmpElement))],
            rules.IframeHosts)));
    }
}

/// <summary>
/// What an embed address is, for the editor's preview card, Content's lists and the renderers' consent placeholders:
/// the provider, whether the tenant allows it, the player's address and the provider's oEmbed text (cached).
/// </summary>
public sealed record PreviewEmbedQuery(string? Url) : IQuery<Result<EmbedPreview>>;

public sealed class PreviewEmbedHandler(EmbedPolicy policy, OEmbedPreviews previews) : IQueryHandler<PreviewEmbedQuery, Result<EmbedPreview>>
{
    public async ValueTask<Result<EmbedPreview>> Handle(PreviewEmbedQuery query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query.Url) || query.Url.Length > EmbedProviders.MaxUrlLength)
            return Result<EmbedPreview>.Invalid(new ValidationError("url",
                Texts.T("Send the https address of a post or a video, at most {0} characters.", EmbedProviders.MaxUrlLength)));
        return Result<EmbedPreview>.Success(await previews.PreviewAsync(query.Url, policy.Current, ct));
    }
}
