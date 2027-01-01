using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace soft.square.net.DynamicFields.Rendering.JsonLd;

/// <summary>
/// JSON-LD as text for a <c>&lt;script type="application/ld+json"&gt;</c>. <see cref="Write"/> keeps letters as they are
/// (Arabic is Arabic, not <c>\u0627…</c>: readable in the page's source, smaller, and what a crawler's text extraction of the
/// script expects); <see cref="Safe"/> then escapes what HTML would read inside a script: <c>&lt;</c> (so no
/// <c>&lt;/script&gt;</c> and no <c>&lt;!--</c>), <c>&gt;</c>, <c>&amp;</c> and the line separators U+2028 and U+2029.
/// JSON has these characters only inside strings, so the escaped text is the same JSON.
/// </summary>
public static class JsonLdText
{
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    private static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>The node as JSON with its letters as they are (not yet safe in a script: see <see cref="Safe"/>).</summary>
    public static string Write(JsonNode node) => node.ToJsonString(Options);

    /// <summary>The JSON with <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>, U+2028 and U+2029 escaped, for the inside of a script element.</summary>
    public static string Safe(string json)
    {
        StringBuilder? safe = null;
        for (var i = 0; i < json.Length; i++)
        {
            var c = json[i];
            if (c is '<' or '>' or '&' or '\u2028' or '\u2029')
            {
                safe ??= new StringBuilder(json.Length + 16).Append(json, 0, i);
                safe.Append((char)92).Append('u').Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
            else safe?.Append(c);
        }
        return safe?.ToString() ?? json;
    }
}
