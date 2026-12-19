using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;

/// <summary>
/// The provider check of Embed values, after either engine has checked their shape (a string of at most
/// <see cref="EmbedProviders.MaxUrlLength"/> characters): the address is one a provider has (<c>embed-unknown</c>), the
/// field takes that provider (<c>embed-not-in-field</c>) and the tenant allows it (<c>embed-not-allowed</c>). Nothing is
/// fetched: it is the address's shape against the provider catalog and the tenant's settings.
/// </summary>
public static class EmbedReferences
{
    public static void Check(IEnumerable<(ContentNode Node, FieldSnapshot Field, string At)> nodes, EmbedRules rules, List<ContentIssue> issues)
    {
        foreach (var (node, field, at) in nodes)
        {
            if (node.Content.ValueKind != JsonValueKind.Object) continue;
            foreach (var p in field.Properties)
            {
                if (p.Kind != PropertyKind.Embed) continue;
                if (!node.Content.TryGetProperty(p.Key, out var value) || value.ValueKind == JsonValueKind.Null) continue;
                var where = $"{at}/content/{Escape(p.Key)}";
                if (p.Multiple)
                {
                    if (value.ValueKind != JsonValueKind.Array) continue;
                    var i = 0;
                    foreach (var element in value.EnumerateArray()) One(p, element, $"{where}/{i++}", rules, issues);
                }
                else One(p, value, where, rules, issues);
            }
        }
    }

    /// <summary>The problem with one address, or null; malformed values (not a string, too long, blank) are the shape check's.</summary>
    public static ContentIssue? Problem(FieldProperty p, string url, EmbedRules rules, string at)
    {
        (string, object?) label = ("label", p.Label);
        if (EmbedProviders.Match(url, rules.IframeHosts) is not { } match)
            return IssueCodes.EmbedUnknown.At(at, label, ("url", url));
        if (p.Embed?.Providers is { Count: > 0 } only && !only.Contains(match.Provider.Key))
            return IssueCodes.EmbedNotInField.At(at, label, ("providers", only.Select(k => EmbedProviders.Find(k)?.Name ?? k).ToList()),
                ("url", url), ("provider", match.Provider.Name));
        if (!rules.Allowed.Contains(match.Provider.Key))
            return IssueCodes.EmbedNotAllowed.At(at, label, ("provider", match.Provider.Name));
        return null;
    }

    private static void One(FieldProperty p, JsonElement value, string at, EmbedRules rules, List<ContentIssue> issues)
    {
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { } url || url.Trim().Length == 0
            || url.Length > EmbedProviders.MaxUrlLength) return;
        if (Problem(p, url, rules, at) is { } issue) issues.Add(issue);
    }

    private static string Escape(string key) => key.Replace("~", "~0").Replace("/", "~1");
}
