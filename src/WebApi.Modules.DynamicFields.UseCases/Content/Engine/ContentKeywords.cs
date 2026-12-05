using System.Text.Json;
using System.Text.RegularExpressions;
using Json.Schema;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// The engine's own reading of four standard string keywords, so content is accepted exactly as the legacy rules
/// accepted it when the schema engine took over (P1c). They are registered in the engine's dialect in place of the
/// library's; the compiled schemas keep the standard keywords.
/// <list type="bullet">
/// <item><c>minLength</c> / <c>maxLength</c> count UTF-16 code units, as the editor and its checks do (the library counts
/// visible characters, so Arabic diacritics and emoji would be counted differently; plain 2020-12 counts code points).</item>
/// <item><c>pattern</c> <c>\S</c> means "not only white space" as .NET's <see cref="string.Trim()"/> reads it.</item>
/// <item><c>format</c> <c>date</c>, <c>date-time</c> and <c>iri</c> use the predicates of <see cref="ContentTreeValidator"/>.</item>
/// </list>
/// </summary>
internal static class ContentKeywords
{
    public static IReadOnlyList<IKeywordHandler> All { get; } =
    [
        new StringKeyword("minLength", (value, text) => text.Length >= value.GetDecimal()),
        new StringKeyword("maxLength", (value, text) => text.Length <= value.GetDecimal()),
        new StringKeyword("pattern", (value, text) => value.GetString() is var pattern && pattern == @"\S"
            ? text.Trim().Length > 0
            : Regex.IsMatch(text, pattern!, RegexOptions.ECMAScript | RegexOptions.CultureInvariant)),
        new StringKeyword("format", (value, text) => value.GetString() switch
        {
            "date" => ContentTreeValidator.IsDate(text),
            "date-time" => ContentTreeValidator.IsDateTime(text),
            "iri" or "uri" => ContentTreeValidator.IsHttpUrl(text),
            _ => true
        })
    ];

    /// <summary>A keyword that asserts on strings only; any other instance passes it.</summary>
    private sealed class StringKeyword(string name, Func<JsonElement, string, bool> holds) : IKeywordHandler
    {
        public string Name => name;
        public object ValidateKeywordValue(JsonElement value) => value.Clone();
        public void BuildSubschemas(KeywordData data, BuildContext context) { }

        public KeywordEvaluation Evaluate(KeywordData data, EvaluationContext context)
        {
            var valid = context.Instance.ValueKind != JsonValueKind.String || holds(data.RawValue, context.Instance.GetString()!);
            return new() { Keyword = name, IsValid = valid, Error = valid ? null : name };
        }
    }
}
