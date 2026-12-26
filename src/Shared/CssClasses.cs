// One source file, compiled into two assemblies: Core (the server: what a field's draft may hold) and
// DynamicFields.Rendering (the page's markup, and the builder's hints). It is linked into both (see each .csproj) and picks
// its namespace from DF_RENDERING. Keep it free of anything but the base class library.
using System.Text.RegularExpressions;

#if DF_RENDERING
namespace soft.square.net.DynamicFields.Rendering;
#else
namespace soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
#endif

/// <summary>
/// The CSS classes of a field and its values on the page. The default one is always there, made from the key:
/// <c>post.news</c> is <c>post-news</c>, its value <c>headline</c> is <c>post-news-headline</c>. The custom ones, written in
/// the builder's Style step, stand after it.
/// </summary>
public static partial class CssClasses
{
    /// <summary>The most a field or a value holds of its own.</summary>
    public const int MaxCount = 20;

    public const int MaxLength = 64;

    /// <summary>A field's default class: its key with <c>-</c> for each dot.</summary>
    public static string Of(string field) => field.Trim().Replace('.', '-');

    /// <summary>A value's default class: the field's, then the value's key as it is written.</summary>
    public static string Of(string field, string value) => $"{Of(field)}-{value.Trim()}";

    /// <summary>The names in a text, separated by spaces or lines, each once; a selector's leading dot is dropped.</summary>
    public static IReadOnlyList<string> Split(string? text) =>
        [.. (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.TrimStart('.')).Where(name => name.Length > 0).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The first name that cannot be used, or null. Letters, digits, <c>-</c>, <c>_</c> and what Tailwind's names have
    /// (<c>md:w-1/2</c>, <c>bg-[#fff]</c>) are allowed; the names AMP keeps for itself are not, as its pages would be refused.
    /// </summary>
    public static string? Invalid(string? text) =>
        Split(text).FirstOrDefault(name => name.Length > MaxLength || !Name().IsMatch(name)
            || name.StartsWith("-amp-", StringComparison.OrdinalIgnoreCase) || name.StartsWith("i-amp", StringComparison.OrdinalIgnoreCase));

    /// <summary>The element's <c>class</c>: the default name, then the custom ones that can be used.</summary>
    public static string Join(string name, string? custom) =>
        string.Join(' ', Split(custom).Where(c => Invalid(c) is null).Prepend(name).Distinct(StringComparer.Ordinal));

    [GeneratedRegex(@"^[\p{L}0-9_!@\[-][\p{L}\p{Mn}0-9_:/.,%#()!@\[\]=&*+-]*$")]
    private static partial Regex Name();
}
