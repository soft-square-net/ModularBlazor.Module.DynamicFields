namespace soft.square.net.DynamicFields.Contracts.Embeds;

/// <summary>
/// A provider an Embed value may come from (<c>GET /embeds/settings</c>): its key (<c>x</c>, <c>youtube</c>,
/// <c>instagram</c>, <c>facebook</c>, <c>iframe</c>), its name, whether the tenant allows it and its AMP component.
/// </summary>
public sealed record EmbedProviderInfo(string Key, string Name, bool Allowed, string AmpElement);

/// <summary>The tenant's embed settings: every provider (allowed or not) and the hosts the generic iframe entry accepts.</summary>
public sealed record EmbedSettingsDto(IReadOnlyList<EmbedProviderInfo> Providers, IReadOnlyList<string> IframeHosts);

/// <summary>
/// What an embed address is (<c>GET /embeds/preview?url=</c>): the provider and item it names, whether the tenant allows
/// it (<see cref="Code"/> says why not: <c>embed-unknown</c>, <c>embed-not-allowed</c>), its canonical address, the
/// address of the provider's player that pages load after the reader consents, and the provider's oEmbed metadata as
/// plain text (title, author, thumbnail; never the provider's HTML). Metadata is absent when the provider did not answer
/// in time, or needs a token the host has not set.
/// </summary>
public sealed record EmbedPreview(
    string Url,
    bool Allowed,
    string? Code = null,
    string? Provider = null,
    string? ProviderName = null,
    string? Id = null,
    string? CanonicalUrl = null,
    string? FrameUrl = null,
    string? Title = null,
    string? AuthorName = null,
    string? ThumbnailUrl = null,
    int? ThumbnailWidth = null,
    int? ThumbnailHeight = null);
