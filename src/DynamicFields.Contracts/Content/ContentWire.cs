using System.Text.Json;

namespace soft.square.net.DynamicFields.Contracts;

/// <summary>
/// One node of a post's content tree, as the consumer (Contents) stores it: the field version it is made with, its
/// values, its style and its child nodes. The root is the post itself and has no parent.
/// </summary>
public sealed record ContentNode(
    string Field,
    int FieldVersion,
    JsonElement Content,
    JsonElement Style,
    IReadOnlyList<ContentNode>? Children = null,
    string? NodeId = null);

/// <summary>
/// The body of <c>POST /content/validate</c>: the tree's root node (the post), and, for the values' rules about files,
/// what the caller knows of the files its Asset values name, by file id.
/// </summary>
public sealed record ContentTree(ContentNode Root, IReadOnlyDictionary<string, ContentFile>? Files = null);

/// <summary>
/// What the caller knows of a file an Asset value names (DynamicFields only has its id): its name, size in bytes and, for
/// an image, size in pixels. Storage gives them. A file not sent, or a fact left out, breaks no rule.
/// </summary>
public sealed record ContentFile(string? Name = null, long? Size = null, int? Width = null, int? Height = null);

/// <summary>The body of <c>POST /content/validate-node</c>: one node's values, without its place in a tree.</summary>
public sealed record NodeValues(string Field, int FieldVersion, JsonElement Content, JsonElement Style,
    IReadOnlyDictionary<string, ContentFile>? Files = null);

/// <summary>
/// One problem, at a JSON Pointer into the submitted tree (<c>/children/1/content/caption</c>). <see cref="Message"/>
/// is the text in the request's culture; <see cref="Code"/> (a flat kebab-case code such as <c>required</c>, null from
/// older servers) and <see cref="Args"/> (its arguments, formatted with the invariant culture) let a caller show its own
/// text instead.
/// </summary>
public sealed record ContentIssue(string Path, string Message, string? Code = null, IReadOnlyDictionary<string, string>? Args = null);

/// <summary>
/// The outcome of checking a content tree: valid, or every problem with its JSON Pointer. <see cref="Issues"/> are the
/// errors: any one makes the content invalid, and consumers refuse on them. <see cref="Warnings"/> are advice that never
/// does, so they travel apart from the issues.
/// </summary>
public sealed record ContentReport(bool Valid, IReadOnlyList<ContentIssue> Issues, IReadOnlyList<ContentIssue> Warnings)
{
    public static ContentReport Of(IReadOnlyList<ContentIssue> issues, IReadOnlyList<ContentIssue>? warnings = null) =>
        new(issues.Count == 0, issues, warnings ?? []);
}

/// <summary>
/// What the caller knows about a file an Asset value names (DynamicFields only has its id): its public address and, for
/// an image or a video, its size in pixels. Storage gives them (the file's public URL, width and height).
/// </summary>
public sealed record JsonLdAsset(string Url, int? Width = null, int? Height = null, string? EncodingFormat = null);

/// <summary>
/// What the caller knows about a post a Reference value names (DynamicFields only has its id and the headline it was picked
/// with): its public address, its current headline and its schema.org type (<c>NewsArticle</c>, ...). Content gives them.
/// A post without one is published with the headline it was picked with, and no address.
/// </summary>
public sealed record JsonLdReference(string? Url = null, string? Headline = null, string? Type = null);

/// <summary>
/// The answer of <c>POST /content/jsonld</c>: a post's schema.org JSON-LD, and the nodes left out because their field
/// version is not published.
/// </summary>
public sealed record JsonLdReport(JsonElement JsonLd, IReadOnlyList<ContentIssue> Skipped);
