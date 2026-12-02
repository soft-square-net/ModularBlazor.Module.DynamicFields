using System.Text.Json;
using System.Text.Json.Nodes;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace soft.square.net.DynamicFields.Rendering.Tests;

/// <summary>
/// The SEO facts of a rendered page, the golden files' content (Module.Seo operations.md, "Golden files"): the head's
/// tags, the headings in order, the images' attributes, the times and the JSON-LD. Markup that doesn't change them (class
/// names, wrappers) doesn't change the golden file.
/// </summary>
public static class SeoFacts
{
    public static JsonObject Of(RenderedDisplay rendered)
    {
        var parser = new HtmlParser();
        var head = parser.ParseDocument($"<html><head>{rendered.Head?.ToHtml()}</head><body>{rendered.Html}</body></html>");
        var body = head.Body!;

        var facts = new JsonObject
        {
            ["display"] = rendered.Report.StarterLayout ? "starter layout" : $"{rendered.Report.Display}{(rendered.Report.StarterDisplay ? " (starter)" : $" r{rendered.Report.Revision}")}",
            ["tree"] = rendered.Report.Tree.ToString(),
            ["amp"] = rendered.Amp
        };

        var tags = new JsonArray();
        foreach (var el in head.Head!.Children)
        {
            if (el.LocalName == "script") continue;
            var line = el.LocalName switch
            {
                "title" => $"title: {el.TextContent}",
                "meta" => $"meta {el.GetAttribute("name") ?? el.GetAttribute("property")}: {el.GetAttribute("content")}",
                "link" => $"link {el.GetAttribute("rel")}{(el.HasAttribute("hreflang") ? $" {el.GetAttribute("hreflang")}" : "")}: {el.GetAttribute("href")}",
                _ => el.OuterHtml
            };
            tags.Add(line);
        }
        facts["head"] = tags;

        facts["headings"] = new JsonArray([.. body.QuerySelectorAll("h1,h2,h3,h4,h5,h6").Select(h => (JsonNode)$"{h.LocalName}: {h.TextContent.Trim()}")]);

        var images = new JsonArray();
        foreach (var img in body.QuerySelectorAll("img, amp-img"))
        {
            var o = new JsonObject { ["tag"] = img.LocalName };
            foreach (var name in (string[])["src", "width", "height", "alt", "loading", "fetchpriority", "sizes", "layout", "data-hero"])
                if (img.GetAttribute(name) is { } v) o[name] = v;
            if (img.GetAttribute("srcset") is { } srcset) o["srcset"] = Summary(srcset);
            if (img.ParentElement is { LocalName: "picture" } picture)
                o["sources"] = new JsonArray([.. picture.QuerySelectorAll("source").Select(s => (JsonNode)$"{s.GetAttribute("type")}: {Summary(s.GetAttribute("srcset") ?? "")}")]);
            images.Add(o);
        }
        facts["images"] = images;
        facts["media"] = new JsonArray([.. body.QuerySelectorAll("video, audio, amp-video, amp-audio").Select(m => (JsonNode)$"{m.LocalName}: {m.GetAttribute("src")}")]);
        facts["times"] = new JsonArray([.. body.QuerySelectorAll("time").Select(t => (JsonNode)$"{t.GetAttribute("data-df-property")}: {t.GetAttribute("datetime")}")]);
        facts["links"] = new JsonArray([.. body.QuerySelectorAll("a[rel]").Select(a => (JsonNode)$"{a.GetAttribute("rel")}: {a.TextContent.Trim()} → {a.GetAttribute("href")}")]);
        facts["jsonLd"] = rendered.Head?.JsonLd?.DeepClone();
        return facts;
    }

    /// <summary>A srcset as its count of candidates and its first and last.</summary>
    private static string Summary(string srcset)
    {
        var items = srcset.Split(", ");
        return items.Length == 1 ? items[0] : $"{items.Length}: {items[0]} … {items[^1]}";
    }

    /// <summary>The headings of the body, as levels.</summary>
    public static IReadOnlyList<int> HeadingLevels(string html) =>
        [.. Body(html).QuerySelectorAll("h1,h2,h3,h4,h5,h6").Select(e => e.LocalName[1] - '0')];

    public static IElement Body(string html) => new HtmlParser().ParseDocument($"<html><body>{html}</body></html>").Body!;

    public static string Pretty(JsonNode node) =>
        node.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}
