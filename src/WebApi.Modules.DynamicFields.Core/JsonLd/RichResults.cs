using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;

/// <summary>
/// The rich result a schema.org type can earn in Google Search and the properties it needs. <see cref="Feature"/> names
/// it (<c>Recipe</c>, <c>Review snippet</c>), or is null for a type Google shows no rich result for (then
/// <see cref="Required"/> is empty). <see cref="Required"/>: without one of them there is no rich result.
/// <see cref="Recommended"/>: the ones of this module's catalog that make it better (Google lists more; those a field
/// cannot hold are left out). <see cref="Source"/>: Google's page for it.
/// </summary>
public sealed record RichResultRequirement(
    string SchemaType,
    string? Feature,
    IReadOnlyList<string> Required,
    IReadOnlyList<string> Recommended,
    string? Source);

/// <summary>A required or recommended property the JSON-LD lacks, and the value of the kind that would carry it (null: none does).</summary>
public sealed record RichResultGap(string Property, bool Required, string? ValueKey, string? ValueLabel);

/// <summary>What a post's JSON-LD lacks for its kind's rich result.</summary>
public sealed record RichResultReport(RichResultRequirement Requirement, IReadOnlyList<RichResultGap> Missing)
{
    /// <summary>Every required property is there (always true when the type has no rich result).</summary>
    public bool Complete => Missing.All(m => !m.Required);
}

/// <summary>
/// Google's rich-result requirements per schema.org type: the one source Module.Seo's <c>rich-result-complete</c> rule
/// reads (through <c>GET /catalog/rich-results</c> and <c>POST /content/rich-result</c>), so neither module keeps a
/// copy. A type takes its own entry, else its nearest ancestor's (<see cref="SchemaOrgCatalog.PathOf"/>): a
/// ReportageNewsArticle is an Article. Checked 2026-12 against developers.google.com/search/docs/appearance/structured-data:
/// Article has no required property (only recommended ones); Review snippets need author, itemReviewed and
/// reviewRating; Recipes name and image; Videos name, thumbnailUrl and uploadDate; Datasets name and description; image
/// metadata contentUrl. How-to, FAQ (outside government and health sites) and fact-check results are no longer shown, so
/// those types have none.
/// </summary>
public static class RichResults
{
    private const string Docs = "https://developers.google.com/search/docs/appearance/structured-data/";

    private static readonly RichResultRequirement[] All =
    [
        new("CreativeWork", null, [], [], null),
        new("Article", "Article", [], ["headline", "image", "datePublished", "dateModified", "author"], Docs + "article"),
        new("ReviewNewsArticle", "Review snippet", ["author", "itemReviewed", "reviewRating"], ["reviewBody", "datePublished", "headline", "image"], Docs + "review-snippet"),
        new("Review", "Review snippet", ["author", "itemReviewed", "reviewRating"], ["reviewBody", "datePublished"], Docs + "review-snippet"),
        new("ClaimReview", null, [], [], null),
        new("HowTo", null, [], [], null),
        new("Recipe", "Recipe", ["name", "image"],
            ["author", "datePublished", "description", "keywords", "prepTime", "cookTime", "totalTime", "recipeIngredient",
             "recipeInstructions", "recipeYield", "recipeCategory", "recipeCuisine"], Docs + "recipe"),
        new("VideoObject", "Video", ["name", "thumbnailUrl", "uploadDate"], ["description", "contentUrl", "embedUrl", "duration"], Docs + "video"),
        new("ImageObject", "Image metadata", ["contentUrl"], ["creator", "creditText", "copyrightHolder", "license"], Docs + "image-license-metadata"),
        new("Dataset", "Dataset", ["name", "description"], ["url", "sameAs", "identifier", "keywords", "license", "creator"], Docs + "dataset"),
        new("FAQPage", null, [], [], null),
    ];

    private static readonly Dictionary<string, RichResultRequirement> ByType = All.ToDictionary(r => r.SchemaType, StringComparer.Ordinal);

    /// <summary>Every entry of the table.</summary>
    public static IReadOnlyList<RichResultRequirement> Table => All;

    /// <summary>
    /// The requirement for a type: its own entry, else its nearest ancestor's, as that type (an unknown type: CreativeWork's,
    /// which has no rich result).
    /// </summary>
    public static RichResultRequirement For(string? schemaType)
    {
        var path = SchemaOrgCatalog.PathOf(schemaType ?? "");
        for (var i = path.Count - 1; i >= 0; i--)
            if (ByType.TryGetValue(path[i], out var found)) return found with { SchemaType = schemaType! };
        return ByType["CreativeWork"] with { SchemaType = schemaType ?? "CreativeWork" };
    }

    /// <summary>
    /// What a post's JSON-LD (built with <see cref="JsonLdOptions.Presence"/>, so a file or a name counts when it is
    /// named) lacks for its kind's rich result, required ones first, each with the root value that would carry it.
    /// </summary>
    public static RichResultReport Check(FieldSnapshot rootField, JsonObject jsonLd)
    {
        ArgumentNullException.ThrowIfNull(rootField);
        ArgumentNullException.ThrowIfNull(jsonLd);
        var requirement = For(rootField.SchemaType);
        var missing = new List<RichResultGap>();
        foreach (var (properties, required) in new[] { (requirement.Required, true), (requirement.Recommended, false) })
            foreach (var property in properties)
            {
                if (Present(jsonLd[property])) continue;
                var value = rootField.Properties.FirstOrDefault(p => p.SchemaProperty == property);
                missing.Add(new RichResultGap(property, required, value?.Key, value?.Label));
            }
        return new RichResultReport(requirement, missing);
    }

    /// <summary>Whether a JSON-LD property says something: not missing, null, blank text, an empty list or an empty object.</summary>
    public static bool Present(JsonNode? node) => node switch
    {
        null => false,
        JsonValue v when v.TryGetValue<string>(out var text) => !string.IsNullOrWhiteSpace(text),
        JsonValue => true,
        JsonArray a => a.Any(Present),
        JsonObject o => o.Any(p => p.Key != "@type" && Present(p.Value)),
        _ => false
    };
}
