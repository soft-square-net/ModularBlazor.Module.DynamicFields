using Microsoft.AspNetCore.Components;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The few Lucide icons the template library's dialogs and the builder's library section draw, as inline SVG (Lucide's
/// own paths, ISC license), so they render without a sprite or a script. Decorative: always <c>aria-hidden</c>; the
/// button or label next to one carries the name.
/// </summary>
public static class DfIcons
{
    private static readonly Dictionary<string, string> Lucide = new(StringComparer.Ordinal)
    {
        ["library"] = "<path d='m16 6 4 14'/><path d='M12 6v14'/><path d='M8 8v12'/><path d='M4 4v16'/>",
        ["x"] = "<path d='M18 6 6 18'/><path d='m6 6 12 12'/>",
        ["image"] = "<rect width='18' height='18' x='3' y='3' rx='2' ry='2'/><circle cx='9' cy='9' r='2'/><path d='m21 15-3.086-3.086a2 2 0 0 0-2.828 0L6 21'/>",
        ["search"] = "<circle cx='11' cy='11' r='8'/><path d='m21 21-4.3-4.3'/>",
        ["tag"] = "<path d='M12.586 2.586A2 2 0 0 0 11.172 2H4a2 2 0 0 0-2 2v7.172a2 2 0 0 0 .586 1.414l8.704 8.704a2.426 2.426 0 0 0 3.42 0l6.58-6.58a2.426 2.426 0 0 0 0-3.42z'/><circle cx='7.5' cy='7.5' r='.5' fill='currentColor'/>",
        ["save"] = "<path d='M15.2 3a2 2 0 0 1 1.4.6l3.8 3.8a2 2 0 0 1 .6 1.4V19a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2z'/><path d='M17 21v-7a1 1 0 0 0-1-1H8a1 1 0 0 0-1 1v7'/><path d='M7 3v4a1 1 0 0 0 1 1h7'/>",
        ["check"] = "<path d='M20 6 9 17l-5-5'/>",
        ["lock"] = "<rect width='18' height='11' x='3' y='11' rx='2' ry='2'/><path d='M7 11V7a5 5 0 0 1 10 0v4'/>",
    };

    /// <summary>The icon as markup (an empty string for an unknown name).</summary>
    public static MarkupString Svg(string name, int size = 16) =>
        Lucide.TryGetValue(name, out var paths)
            ? new MarkupString($"<svg class=\"df-icon\" xmlns=\"http://www.w3.org/2000/svg\" width=\"{size}\" height=\"{size}\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\" focusable=\"false\">{paths}</svg>")
            : new MarkupString("");
}
