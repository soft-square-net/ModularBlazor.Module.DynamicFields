using System.Net.Http.Json;
using System.Text.Json;

namespace soft.square.net.Module.DynamicFields.Suggestions;

/// <summary>
/// Where the "Suggested" chips of the Keyword and Term values come from: a small port, so DynamicFields needs no
/// reference to Module.Seo. The default is <see cref="SeoConceptSuggestions"/> (Module.Seo's API through the gateway);
/// a host or a test may register its own in the container. Neither method throws for a missing or failing source:
/// no suggestions means no chips.
/// </summary>
public interface IConceptSuggestions
{
    /// <summary>The post's suggestions for one language (null: its original language); empty when there are none or no source answers.</summary>
    Task<IReadOnlyList<SuggestedConcept>> GetAsync(string postId, string? culture, CancellationToken cancellationToken = default);

    /// <summary>Hides a suggestion on this post. Answers whether it was dismissed (false: not allowed, or no source).</summary>
    Task<bool> DismissAsync(string postId, SuggestedConcept suggestion, CancellationToken cancellationToken = default);
}

/// <summary>
/// The suggestions of Module.Seo (wave 7b): <c>GET /api/seo/suggestions/{postId}?culture=</c> and
/// <c>POST /api/seo/suggestions/{postId}/dismiss</c> with <c>{ conceptId }</c> or <c>{ name }</c>, read as plain JSON
/// (no Module.Seo client). When Module.Seo isn't installed the gateway answers 404; that, any other failed answer, an
/// unreachable gateway or a body it can't read are all "no suggestions", never an error.
/// </summary>
public sealed class SeoConceptSuggestions(HttpClient http) : IConceptSuggestions
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<SuggestedConcept>> GetAsync(string postId, string? culture, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(postId)) return [];
        var url = $"api/seo/suggestions/{Uri.EscapeDataString(postId.Trim())}"
                  + (string.IsNullOrWhiteSpace(culture) ? "" : $"?culture={Uri.EscapeDataString(culture.Trim())}");
        try
        {
            using var response = await http.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode) return [];
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(Web, cancellationToken);
            return SuggestedChips.Parse(body);
        }
        catch (Exception ex) when (Quiet(ex, cancellationToken))
        {
            return [];
        }
    }

    public async Task<bool> DismissAsync(string postId, SuggestedConcept suggestion, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(postId)) return false;
        object body = suggestion.ConceptId is { } id ? new { conceptId = id } : new { name = suggestion.Name };
        try
        {
            using var response = await http.PostAsJsonAsync($"api/seo/suggestions/{Uri.EscapeDataString(postId.Trim())}/dismiss", body, Web, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (Quiet(ex, cancellationToken))
        {
            return false;
        }
    }

    /// <summary>
    /// The failures that mean "no source": network, a body that isn't JSON, a timeout, a session whose token can't be
    /// had (the chips never send the user to sign in). The caller's own cancellation still throws.
    /// </summary>
    private static bool Quiet(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or JsonException or NotSupportedException
        || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        || ex.GetType().Name == "AccessTokenNotAvailableException"; // by name: the type lives in the host's WebAssembly package
}
