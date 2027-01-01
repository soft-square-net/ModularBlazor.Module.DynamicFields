using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>The names of keyword concepts, for keywords shown as chips rather than as ids.</summary>
public interface IConceptNames
{
    /// <summary>
    /// The names of these concepts in <paramref name="language"/> (else each one's own first name), by id; one left out is
    /// unknown (Keywords not installed or not allowed, or no such concept), never an error.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetAsync(IReadOnlyList<string> ids, string? language, CancellationToken cancellationToken = default);
}

/// <summary>Keywords' API: <c>GET api/keywords/concepts/lookup?ids=…&amp;language=…</c> (concept ids are numbers).</summary>
public sealed class KeywordsApiConceptNames(HttpClient http) : IConceptNames
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    public async Task<IReadOnlyDictionary<string, string>> GetAsync(IReadOnlyList<string> ids, string? language, CancellationToken cancellationToken = default)
    {
        var numbers = ids.Select(i => int.TryParse(i, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : (int?)null)
            .OfType<int>().Distinct().Take(100).ToList();
        if (numbers.Count == 0) return None;
        try
        {
            var query = string.Join('&', numbers.Select(n => "ids=" + n.ToString(CultureInfo.InvariantCulture)));
            if (!string.IsNullOrWhiteSpace(language)) query += "&language=" + Uri.EscapeDataString(language);
            using var response = await http.GetAsync("api/keywords/concepts/lookup?" + query, cancellationToken);
            if (!response.IsSuccessStatusCode) return None;
            var found = await response.Content.ReadFromJsonAsync<List<Concept>>(Web, cancellationToken) ?? [];
            return found.Where(c => c.Name is { Length: > 0 }).ToDictionary(c => c.Id.ToString(CultureInfo.InvariantCulture), c => c.Name!);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or NotSupportedException or AccessTokenNotAvailableException
                                  || e is TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return None;
        }
    }

    private sealed record Concept(int Id, string? Name);
}
