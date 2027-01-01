using System.Text.Json;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Dialogs;

// The node editor as an inline panel, for a host that shows DynamicFields' editor inside one of its own panes (the
// Content Designer's Properties, ContentDesigner E3). It is a dock panel of a hosting point no dock lists
// ("contentdesigner.values"): the host finds it with IStudioPanels.For(NodeEditorKeys.Studio) and mounts it with the
// platform's mb-module-panel root component (contribution id + ContextKey), so it never references this module.
[assembly: DockPanel(NodeEditorKeys.PanelId, "Values", typeof(NodeEditorPanel), ForStudio = NodeEditorKeys.Studio,
    ForContext = new[] { NodeEditorKeys.Request }, Icon = "list", Order = 10)]

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The page-context keys of the host ↔ node editor panel contract (JSON values, web naming). The host sets
/// <see cref="Request"/> (a <see cref="NodeEditorRequest"/>) and mounts the panel; the panel checks the values with the
/// server when Apply is pressed and sets <see cref="Apply"/> (a <see cref="NodeEditorAnswer"/>). The host saves where the
/// values live (Content, say), clears <see cref="Apply"/> and sets a new request (a new token) with what was saved. The
/// panel never saves: who may change the values, and how, stays the host's.
/// </summary>
public static class NodeEditorKeys
{
    /// <summary>The hosting point's key (the panel's <c>ForStudio</c>): no dock lists it, a host mounts it inline.</summary>
    public const string Studio = "contentdesigner.values";

    /// <summary>The panel's local id; its contribution id is "Module.DynamicFields:node-editor".</summary>
    public const string PanelId = "node-editor";

    /// <summary>Set by the host: the node to edit (<see cref="NodeEditorRequest"/>). The panel's context key.</summary>
    public const string Request = "dynamicfields.node";

    /// <summary>Set by the panel when the user applied checked values (<see cref="NodeEditorAnswer"/>); the host clears it.</summary>
    public const string Apply = "dynamicfields.node.apply";

    /// <summary>
    /// Set by the panel to the request's token when the user starts changing it (once per token): the host may take
    /// the content's lock then, as it does when text is edited in place.
    /// </summary>
    public const string Editing = "dynamicfields.node.editing";

    /// <summary>
    /// Set by the panel while its values differ from the request's (a <see cref="NodeEditorDraft"/>, again on each
    /// change) and cleared when they no longer do: the host may check or show what is not applied yet. Never saved.
    /// </summary>
    public const string Draft = "dynamicfields.node.draft";
}

/// <summary>
/// What the host asks the panel to edit. <see cref="Token"/> changes whenever the host's values change (loaded anew,
/// saved, changed by someone else): the panel then shows them, dropping what was typed. The other properties are those
/// of the edit-content dialog's parameters.
/// </summary>
/// <param name="Busy">The host is saving: Apply waits.</param>
/// <param name="Issues">The host's own refusals by owner path (<c>/content/{key}</c>), shown beside the values.</param>
public sealed record NodeEditorRequest(
    string Token,
    string Field,
    int? Version = null,
    JsonElement? Content = null,
    JsonElement? Style = null,
    string? NodeId = null,
    string? PostId = null,
    string? Culture = null,
    string? Mode = null,
    string? Focus = null,
    bool ReadOnly = false,
    string? Reason = null,
    bool Busy = false,
    Dictionary<string, string>? Issues = null,
    bool RichTextReadOnly = false,
    string? RichTextReason = null)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The request in a context value; null when it is not one.</summary>
    public static NodeEditorRequest? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var request = JsonSerializer.Deserialize<NodeEditorRequest>(json, Web);
            return request is { Token.Length: > 0, Field.Length: > 0 } ? request : null;
        }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Web);
}

/// <summary>The values the panel holds, not applied and not checked, for the request <see cref="Token"/>.</summary>
public sealed record NodeEditorDraft(string Token, JsonElement Content, JsonElement Style)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static NodeEditorDraft? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<NodeEditorDraft>(json, Web); }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Web);
}

/// <summary>The values the user applied, checked by the server (validate-node), for the request <see cref="Token"/>.</summary>
/// <param name="N">Counts up per apply, so the same values applied twice are two answers.</param>
public sealed record NodeEditorAnswer(string Token, long N, string Field, int Version, string? NodeId, JsonElement Content, JsonElement Style)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static NodeEditorAnswer? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<NodeEditorAnswer>(json, Web); }
        catch (JsonException) { return null; }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Web);
}
