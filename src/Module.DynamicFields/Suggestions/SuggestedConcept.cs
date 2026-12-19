using System.Text.Json;
using soft.square.net.Module.DynamicFields.Dialogs;

namespace soft.square.net.Module.DynamicFields.Suggestions;

/// <summary>
/// One concept suggested for a post (Module.Seo's <c>SuggestionDto</c>, design.md "Keyword suggestions"): a concept id,
/// or a new name with no concept yet; its score, the reasons (in the reader's language) and the Keyword value it goes in.
/// </summary>
/// <param name="ConceptId">The concept's id; null for a new name (AI), which a concept has to be created for first.</param>
/// <param name="Name">The concept's label in the language asked, or the new name.</param>
/// <param name="Type">Its schema.org type, when known (for a new name, the source's guess).</param>
/// <param name="Score">0 to 1, best first.</param>
/// <param name="Reasons">Why it is suggested ("In the headline", "3 times in the body", ...).</param>
/// <param name="Value">The key of the post's value it goes in; null when the post kind has none.</param>
/// <param name="Key">What dismisses it: the concept id, or <c>name:</c> and the new name.</param>
public sealed record SuggestedConcept(
    string? ConceptId,
    string Name,
    string? Type,
    double Score,
    IReadOnlyList<string> Reasons,
    string? Value,
    string Key)
{
    /// <summary>A new name: no concept yet, so "Create concept" instead of adding it.</summary>
    public bool IsNew => ConceptId is null;

    /// <summary>What the chip says on hover: the reasons, one per line.</summary>
    public string ReasonsText => string.Join("\n", Reasons);
}

/// <summary>The rules of the "Suggested" chips, apart from the screen (so they are tested without a browser).</summary>
public static class SuggestedChips
{
    /// <summary>The most chips one value shows.</summary>
    public const int MaxChips = 12;

    /// <summary>
    /// The capability of a dialog that creates a concept from a suggested name (wave 7c, Keywords' create concept):
    /// called with <c>{ name, type?, language? }</c>, it answers <c>{ id }</c> (or <c>{ ids: [id] }</c>) with the new
    /// concept, or is canceled.
    /// </summary>
    public const string CreateConceptCapability = "create:concept";

    /// <summary>The dialog id used when no dialog declares <see cref="CreateConceptCapability"/>.</summary>
    public const string CreateConceptDialog = "Module.Keywords/create-concept";

    /// <summary>
    /// The suggestions one value shows: those whose <see cref="SuggestedConcept.Value"/> is the value's key, without
    /// the concepts it already holds, best first, at most <see cref="MaxChips"/>.
    /// </summary>
    public static IReadOnlyList<SuggestedConcept> ForValue(IEnumerable<SuggestedConcept>? suggestions, string valueKey, IEnumerable<string> chosen)
    {
        if (suggestions is null) return [];
        var have = new HashSet<string>(chosen.Select(c => c.Trim()).Where(c => c.Length > 0), StringComparer.Ordinal);
        return [.. suggestions
            .Where(s => string.Equals(s.Value, valueKey, StringComparison.Ordinal))
            .Where(s => s.ConceptId is null || !have.Contains(s.ConceptId))
            .OrderByDescending(s => s.Score).ThenBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .Take(MaxChips)];
    }

    /// <summary>The ids a value holds now (a multiple value's items, else its text).</summary>
    public static IEnumerable<string> Chosen(ContentEditorState.ValueState value) =>
        value.Multiple ? value.Items : [value.Text];

    /// <summary>
    /// Adds a concept to the value, as the picker would: a multiple value gets it after what it holds (blank rows
    /// dropped, never twice); a single value holds it in place of what it had. Answers whether the value changed.
    /// </summary>
    public static bool Add(ContentEditorState.ValueState value, string conceptId)
    {
        var id = conceptId.Trim();
        if (id.Length == 0) return false;
        if (!value.Multiple)
        {
            if (value.Text.Trim() == id) return false;
            value.Text = id;
            return true;
        }
        if (value.Items.Any(i => i.Trim() == id)) return false;
        value.Items.RemoveAll(i => i.Trim().Length == 0);
        value.Items.Add(id);
        return true;
    }

    /// <summary>
    /// A post id as a caller passes it to the edit-content dialog (<c>postId</c>): a string or a number. Null when it is
    /// missing or blank.
    /// </summary>
    public static string? PostIdOf(JsonElement? postId) => postId switch
    {
        { ValueKind: JsonValueKind.String } s when s.GetString() is { } text && text.Trim().Length > 0 => text.Trim(),
        { ValueKind: JsonValueKind.Number } n => n.GetRawText(),
        _ => null
    };

    /// <summary>
    /// The suggestions in Module.Seo's answer to <c>GET /api/seo/suggestions/{postId}</c> (<c>PostSuggestionsDto</c>).
    /// Anything it can't read (no array, a suggestion with neither an id nor a name) is left out; never throws on shape.
    /// </summary>
    public static IReadOnlyList<SuggestedConcept> Parse(JsonElement answer)
    {
        if (answer.ValueKind != JsonValueKind.Object || !TryGet(answer, "suggestions", out var list) || list.ValueKind != JsonValueKind.Array)
            return [];
        var result = new List<SuggestedConcept>();
        foreach (var item in list.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var id = Text(item, "conceptId");
            var name = Text(item, "name") ?? id;
            if (name is null) continue;
            var reasons = TryGet(item, "reasons", out var r) && r.ValueKind == JsonValueKind.Array
                ? r.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).Where(x => x.Length > 0).ToList()
                : [];
            var score = TryGet(item, "score", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetDouble(out var d) ? d : 0;
            var key = Text(item, "key") ?? (id ?? $"name:{name.ToLowerInvariant()}");
            result.Add(new SuggestedConcept(id, name, Text(item, "type"), score, reasons, Text(item, "value"), key));
        }
        return result;
    }

    private static string? Text(JsonElement item, string name) =>
        TryGet(item, name, out var v) ? v.ValueKind switch
        {
            JsonValueKind.String when v.GetString() is { } s && s.Trim().Length > 0 => s.Trim(),
            JsonValueKind.Number => v.GetRawText(),
            _ => null
        } : null;

    /// <summary>A property by its web name, ignoring case (Module.Seo answers camelCase; a host may not).</summary>
    private static bool TryGet(JsonElement item, string name, out JsonElement value)
    {
        if (item.TryGetProperty(name, out value)) return true;
        foreach (var p in item.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; }
        value = default;
        return false;
    }

    /// <summary>
    /// The id a create-concept dialog answers with: <c>{ id }</c>, <c>{ conceptId }</c> or <c>{ ids: [id, ...] }</c>
    /// (the first), a string or a number. Null when it answers none.
    /// </summary>
    public static string? CreatedId(JsonElement? answer)
    {
        if (answer is not { ValueKind: JsonValueKind.Object } a) return null;
        foreach (var name in new[] { "id", "conceptId" })
            if (Text(a, name) is { } id) return id;
        if (TryGet(a, "ids", out var ids) && ids.ValueKind == JsonValueKind.Array)
            foreach (var x in ids.EnumerateArray())
                if (x.ValueKind is JsonValueKind.String or JsonValueKind.Number && (x.ValueKind == JsonValueKind.Number ? x.GetRawText() : x.GetString()) is { Length: > 0 } first)
                    return first.Trim();
        return null;
    }
}
