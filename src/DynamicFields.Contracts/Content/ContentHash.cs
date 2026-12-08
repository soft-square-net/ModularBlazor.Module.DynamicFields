using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// The content hash of a node's subtree, which <c>POST /content/validate-partial</c> keys unchanged subtrees on. Callers
/// and DynamicFields compute it with this one helper, so the two always agree. The algorithm (docs/partial-validate.md):
/// <list type="number">
/// <item>Each child's hash is computed first (a Merkle tree: a parent's hash covers its children through their hashes).</item>
/// <item>The node is written as the canonical JSON of
///   <c>{"children":[…child hashes…],"content":…,"field":…,"fieldVersion":…,"nodeId":…,"style":…}</c>.
///   <c>children</c> is always there (<c>[]</c> for none; a missing child is <c>null</c>); <c>content</c> and <c>style</c>
///   are left out when absent or JSON <c>null</c> (the checks treat both alike); <c>nodeId</c> is left out when null.</item>
/// <item>The UTF-8 bytes of that text are hashed with SHA-256; the hash is the 64 lowercase hexadecimal digits.</item>
/// </list>
/// Canonical JSON (<see cref="Canonical(JsonElement)"/>): no white space; an object's members sorted by name in ordinal
/// (UTF-16 code unit) order, a name that repeats keeping its members' order; arrays in their order; a string by its
/// value (so <c>"A"</c> and <c>"A"</c> are one string), written with only <c>"</c>, <c>\</c> and the control characters
/// escaped (<c>\b \f \n \r \t</c>, the others as <c>\u00xx</c> in lowercase); a number as its JSON text, unchanged
/// (<c>1.0</c> and <c>1</c> differ: a different hash only ever means "changed", never a wrong answer); <c>true</c>,
/// <c>false</c>, <c>null</c>.
/// </summary>
public static class ContentHash
{
    /// <summary>The hash of <paramref name="node"/>'s subtree.</summary>
    public static string Of(ContentNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Walk(node, "", null);
    }

    /// <summary>The hash of every subtree of <paramref name="root"/>, by its JSON Pointer (the root is <c>""</c>).</summary>
    public static IReadOnlyDictionary<string, string> Subtrees(ContentNode root)
    {
        ArgumentNullException.ThrowIfNull(root);
        var all = new Dictionary<string, string>(StringComparer.Ordinal);
        Walk(root, "", (at, _, hash) => all[at] = hash);
        return all;
    }

    /// <summary>
    /// Walks the subtree, children first, and calls <paramref name="visit"/> with each node, its JSON Pointer and its hash.
    /// </summary>
    public static string Walk(ContentNode node, string at, Action<string, ContentNode, string>? visit)
    {
        var children = node.Children ?? [];
        var hashes = new string?[children.Count];
        for (var i = 0; i < children.Count; i++)
            hashes[i] = children[i] is { } child ? Walk(child, $"{at}/children/{i}", visit) : null;
        var hash = Hash(NodeText(node, hashes));
        visit?.Invoke(at, node, hash);
        return hash;
    }

    /// <summary>The canonical JSON a node is hashed as, given its children's hashes.</summary>
    public static string NodeText(ContentNode node, IReadOnlyList<string?> childHashes)
    {
        var text = new StringBuilder();
        text.Append("{\"children\":[");
        for (var i = 0; i < childHashes.Count; i++)
        {
            if (i > 0) text.Append(',');
            if (childHashes[i] is { } h) String(text, h); else text.Append("null");
        }
        text.Append(']');
        if (Has(node.Content)) { text.Append(",\"content\":"); Value(text, node.Content); }
        text.Append(",\"field\":");
        if (node.Field is null) text.Append("null"); else String(text, node.Field);
        text.Append(",\"fieldVersion\":").Append(node.FieldVersion.ToString(CultureInfo.InvariantCulture));
        if (node.NodeId is { } id) { text.Append(",\"nodeId\":"); String(text, id); }
        if (Has(node.Style)) { text.Append(",\"style\":"); Value(text, node.Style); }
        text.Append('}');
        return text.ToString();
    }

    private static bool Has(JsonElement value) => value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);

    /// <summary>The canonical JSON of a value (see the class).</summary>
    public static string Canonical(JsonElement value)
    {
        var text = new StringBuilder();
        Value(text, value);
        return text.ToString();
    }

    /// <summary>SHA-256 of the text's UTF-8 bytes, as 64 lowercase hexadecimal digits.</summary>
    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static void Value(StringBuilder text, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                text.Append('{');
                var first = true;
                // OrderBy is stable: members that repeat a name keep their order.
                foreach (var member in value.EnumerateObject().OrderBy(m => m.Name, StringComparer.Ordinal))
                {
                    if (!first) text.Append(',');
                    first = false;
                    String(text, member.Name);
                    text.Append(':');
                    Value(text, member.Value);
                }
                text.Append('}');
                return;
            case JsonValueKind.Array:
                text.Append('[');
                var i = 0;
                foreach (var item in value.EnumerateArray())
                {
                    if (i++ > 0) text.Append(',');
                    Value(text, item);
                }
                text.Append(']');
                return;
            case JsonValueKind.String: String(text, value.GetString()!); return;
            case JsonValueKind.Number: text.Append(value.GetRawText()); return;
            case JsonValueKind.True: text.Append("true"); return;
            case JsonValueKind.False: text.Append("false"); return;
            case JsonValueKind.Null: text.Append("null"); return;
            default: throw new ArgumentException("A value that is absent has no canonical JSON.", nameof(value));
        }
    }

    private static void String(StringBuilder text, string value)
    {
        text.Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '"': text.Append("\\\""); break;
                case '\\': text.Append("\\\\"); break;
                case '\b': text.Append("\\b"); break;
                case '\f': text.Append("\\f"); break;
                case '\n': text.Append("\\n"); break;
                case '\r': text.Append("\\r"); break;
                case '\t': text.Append("\\t"); break;
                case < ' ': text.Append("\\u00").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture)); break;
                default: text.Append(c); break;
            }
        }
        text.Append('"');
    }
}
