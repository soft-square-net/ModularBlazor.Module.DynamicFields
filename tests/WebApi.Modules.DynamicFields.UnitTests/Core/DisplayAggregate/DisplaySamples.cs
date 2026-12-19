using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using static soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Samples;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests.Core.DisplayAggregate;

/// <summary>Displays of the sample fields, written as an editor sends them.</summary>
public static class DisplaySamples
{
    public static DisplayDraft Parse(string json) => JsonSerializer.Deserialize<DisplayDraft>(json, DisplayJson.Options)!;

    public static DisplayNode NodeOf(string json) => JsonSerializer.Deserialize<DisplayNode>(json, DisplayJson.Options)!;

    /// <summary>The image card of the design: a stack of the image, the caption when there is one, and the credit.</summary>
    public static DisplayDraft ImageCard(string? fits = null) => Parse($$"""
        {
          "title": { "en": "Card", "ar": "بطاقة" },
          {{(fits is null ? "" : $"\"fits\": \"{fits}\",")}}
          "trees": {
            "default": {
              "kind": "stack", "id": "root", "tokens": { "spacing": "sm" },
              "children": [
                { "kind": "value", "id": "image", "property": "asset", "as": "image", "options": { "aspect": "16:9" } },
                { "kind": "value", "property": "caption", "as": "text", "if": { "has-value": "caption" } },
                { "kind": "value", "property": "credit", "as": "badge", "tokens": { "tone": "muted" } }
              ]
            },
            "amp": { "kind": "value", "id": "image", "property": "asset", "as": "image" }
          }
        }
        """);

    /// <summary>One tree for the image field, the default only.</summary>
    public static DisplayDraft WithTree(string tree, string? fits = null) =>
        new(new Dictionary<string, string> { ["en"] = "Test" }, new DisplayTrees(NodeOf(tree)), fits);

    public static FieldSnapshot ImageV1 { get; } = Publish("block.image", Image(), new Dictionary<string, int>());

    /// <summary>The image field at version 2: the credit removed.</summary>
    public static FieldSnapshot ImageV2 { get; } = ImageV1 with
    {
        Version = 2,
        Properties = [.. ImageV1.Properties.Where(p => p.Key != "credit")]
    };

    public static FieldSnapshot NewsV1 { get; } =
        Publish("post.news", NewsPost(), new Dictionary<string, int> { ["block.paragraph"] = 1, ["block.image"] = 1 });
}
