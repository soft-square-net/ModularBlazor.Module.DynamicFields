using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.DynamicFields.Rendering.Host;
using soft.square.net.DynamicFields.Rendering.Model;

namespace soft.square.net.DynamicFields.Rendering;

/// <summary>
/// Where a rich-text value sits, as far as the renderer can tell from its field, its property and the display around it.
/// Keyword links (<c>Seo.Linking</c>) go only into <see cref="Body"/>; the others are what the library must skip as a whole.
/// </summary>
public enum RichTextPlace
{
    /// <summary>Running text: a paragraph, a body, a transcript.</summary>
    Body,

    /// <summary>A heading or a title (schema.org <c>headline</c>, <c>alternativeHeadline</c>, <c>name</c>).</summary>
    Heading,

    /// <summary>Inside a display's <c>link</c> node: the whole value is already a link.</summary>
    Link,

    /// <summary>A quotation (a <c>Quotation</c> field, or a <c>citation</c> property).</summary>
    Quotation,

    /// <summary>A caption or a credit (<c>caption</c>, <c>creditText</c>).</summary>
    Caption,

    /// <summary>Code (a <c>SoftwareSourceCode</c> field, or a <c>text</c> of one).</summary>
    Code
}

/// <summary>
/// What a <see cref="IRichTextProcessor"/> is told about one rich-text value: the page's culture, where the value sits
/// (<see cref="Place"/>), the content, field, property and display node it comes from, the post being rendered
/// (<see cref="Root"/>), what the host gave (<see cref="Sources"/>, <see cref="Page"/>), and <see cref="State"/>, shared by
/// every call of one render, in document order (for "first occurrence only" and "at most N per post").
/// </summary>
public sealed record RichTextContext(
    string Culture,
    RichTextPlace Place,
    RenderContent Content,
    RenderField Field,
    RenderProperty Property,
    DisplayNode Node,
    RenderContent Root,
    RenderMode Mode,
    Device Device,
    bool Amp,
    bool Preview,
    int Depth,
    int Index,
    RenderSources Sources,
    PageInfo Page,
    IDictionary<string, object?> State)
{
    /// <summary>The display node's id (stable across revisions), or null.</summary>
    public string? NodeId => Node.Id;

    /// <summary>The content's node id in the content tree (a block's id), or null.</summary>
    public string? ContentId => Content.NodeId;
}

/// <summary>
/// A hook that post-processes the HTML of rendered rich text, for example <c>Seo.Linking</c>, which links a post's
/// concepts where they appear in its body. Register it with
/// <see cref="RichTextServices.AddRichTextProcessor{T}(IServiceCollection, ServiceLifetime)"/>; every render through
/// <see cref="DisplayView"/> (<see cref="DisplayPageRenderer"/>, <c>&lt;FieldDisplay&gt;</c>) then calls it.
/// <para>The contract:</para>
/// <list type="bullet">
/// <item>It runs for each rich-text value shown <c>as: rich</c> (not <c>excerpt</c>, which is plain text), once per item
/// of a multiple value, in document order, synchronously (rendering is synchronous: fetch what you need before the render
/// and give it through <see cref="RenderSources"/> or a scoped service).</item>
/// <item><paramref name="html"/> is already sanitized (<see cref="Rich.Sanitize"/>): only the elements
/// <c>p br strong b em i u s sub sup a ul ol li blockquote h2..h6 span code mark</c>, no attributes but <c>href</c> and
/// <c>rel</c> on links. Text is HTML-encoded.</item>
/// <item>Parts to leave alone are recognisable by their elements (<see cref="RichTextHtml.SkippedElements"/>: headings,
/// links, quotations, code); <see cref="RichTextHtml.MapText"/> calls back only for the text outside them. Whole values
/// that are headings, links, quotations, captions or code have their <see cref="RichTextContext.Place"/> set, and a
/// processor is only called for them when <see cref="Accepts"/> says so (by default only for <see cref="RichTextPlace.Body"/>).</item>
/// <item>What it returns is written as is, not sanitized again: it must keep the markup well formed and encode what it
/// inserts. On AMP pages (<see cref="RichTextContext.Amp"/>) it must insert only AMP-valid markup.</item>
/// <item>If it throws, the value is written as it was before that processor and the render's report says so; a page is
/// never lost to a hook.</item>
/// </list>
/// Processors run by <see cref="Order"/>, then in the order they were registered, each on the previous one's output.
/// </summary>
public interface IRichTextProcessor
{
    /// <summary>Lower runs first (default 0).</summary>
    int Order => 0;

    /// <summary>Whether to process this value; by default only running text (<see cref="RichTextPlace.Body"/>).</summary>
    bool Accepts(RichTextContext context) => context.Place == RichTextPlace.Body;

    /// <summary>The value's HTML after processing.</summary>
    string Process(string html, RichTextContext context);
}

/// <summary>Registering rich-text processors (Content, ContentDesigner and Module.Seo plug <c>Seo.Linking</c> in this way).</summary>
public static class RichTextServices
{
    /// <summary>
    /// Adds a processor every render calls (scoped by default, so it may read the request's services). Adding the same
    /// type twice adds it once.
    /// </summary>
    public static IServiceCollection AddRichTextProcessor<T>(this IServiceCollection services, ServiceLifetime lifetime = ServiceLifetime.Scoped)
        where T : class, IRichTextProcessor
    {
        services.TryAddEnumerable(new ServiceDescriptor(typeof(IRichTextProcessor), typeof(T), lifetime));
        return services;
    }

    /// <summary>Adds a processor instance (a singleton).</summary>
    public static IServiceCollection AddRichTextProcessor(this IServiceCollection services, IRichTextProcessor processor)
    {
        services.AddSingleton(processor);
        return services;
    }
}

/// <summary>Helpers for processors working on the renderer's sanitized rich text.</summary>
public static partial class RichTextHtml
{
    /// <summary>
    /// The elements whose text a keyword pass must leave alone: headings, links, quotations and code (and, should a
    /// processor before it add them, <c>q</c>, <c>cite</c>, <c>pre</c>, <c>figcaption</c>, <c>button</c> and <c>label</c>).
    /// </summary>
    public static IReadOnlySet<string> SkippedElements { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "h1", "h2", "h3", "h4", "h5", "h6", "a", "blockquote", "q", "cite", "code", "pre", "kbd", "samp", "figcaption", "button", "label" };

    /// <summary>
    /// Calls <paramref name="map"/> for each run of text outside <paramref name="skip"/> (default
    /// <see cref="SkippedElements"/>), in document order, and puts its result in the run's place; tags and skipped parts
    /// are kept as they are. A run is HTML-encoded text and may be replaced with markup (encode what you insert).
    /// </summary>
    public static string MapText(string html, Func<string, string> map, IReadOnlySet<string>? skip = null)
    {
        ArgumentNullException.ThrowIfNull(map);
        skip ??= SkippedElements;
        var output = new StringBuilder(html.Length + 64);
        var open = new List<string>();
        var position = 0;
        foreach (Match m in Tag().Matches(html))
        {
            Run(html.AsSpan(position, m.Index - position));
            position = m.Index + m.Length;
            output.Append(m.Value);
            var name = m.Groups[2].Value.ToLowerInvariant();
            if (!skip.Contains(name) || m.Value.EndsWith("/>", StringComparison.Ordinal)) continue;
            if (m.Groups[1].Value == "/")
            {
                var at = open.LastIndexOf(name);
                if (at >= 0) open.RemoveRange(at, open.Count - at);
            }
            else open.Add(name);
        }
        Run(html.AsSpan(position));
        return output.ToString();

        void Run(ReadOnlySpan<char> text)
        {
            if (text.IsEmpty) return;
            if (open.Count > 0) output.Append(text);
            else output.Append(map(text.ToString()));
        }
    }

    /// <summary>Where a rich-text value sits, from its field and property (a <c>link</c> node around it is the caller's to say).</summary>
    public static RichTextPlace PlaceOf(RenderField field, RenderProperty property) =>
        (field.SchemaType, property.SchemaProperty) switch
        {
            (_, "headline" or "alternativeHeadline" or "name") => RichTextPlace.Heading,
            ("Quotation", _) or (_, "citation") => RichTextPlace.Quotation,
            (_, "caption" or "creditText") => RichTextPlace.Caption,
            ("SoftwareSourceCode", _) => RichTextPlace.Code,
            _ => RichTextPlace.Body
        };

    [GeneratedRegex(@"<\s*(/?)\s*([a-zA-Z][a-zA-Z0-9]*)([^>]*)>")]
    private static partial Regex Tag();
}
