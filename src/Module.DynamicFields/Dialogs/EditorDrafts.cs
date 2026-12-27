using System.Text.Json;
using Microsoft.JSInterop;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>Where a draft is kept: this browser's local storage (nothing goes to the server, so it makes no revision).</summary>
public interface IDraftStorage
{
    Task<string?> GetAsync(string key);

    Task SetAsync(string key, string value);

    Task RemoveAsync(string key);
}

/// <summary><see cref="IDraftStorage"/> over <c>window.localStorage</c>; a browser that refuses it (private mode, full) keeps nothing, without an error.</summary>
public sealed class BrowserDraftStorage(IJSRuntime js) : IDraftStorage
{
    public async Task<string?> GetAsync(string key)
    {
        try { return await js.InvokeAsync<string?>("localStorage.getItem", key); }
        catch (Exception e) when (e is JSException or InvalidOperationException or JSDisconnectedException) { return null; }
    }

    public async Task SetAsync(string key, string value)
    {
        try { await js.InvokeVoidAsync("localStorage.setItem", key, value); }
        catch (Exception e) when (e is JSException or InvalidOperationException or JSDisconnectedException) { }
    }

    public async Task RemoveAsync(string key)
    {
        try { await js.InvokeVoidAsync("localStorage.removeItem", key); }
        catch (Exception e) when (e is JSException or InvalidOperationException or JSDisconnectedException) { }
    }
}

/// <summary>
/// What the editor dialog keeps while someone types: the form's content and style, in this browser, per user, tenant, field,
/// node, post and language. It is a safety net against a closed tab or a click outside the dialog, not a second copy of the
/// post: it is offered back the next time the same node is opened (restore or discard), is removed when the dialog saves, and
/// is dropped after <see cref="MaxAge"/>.
/// </summary>
public sealed class EditorDrafts(IDraftStorage storage, TimeProvider clock)
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(7);

    private const string Prefix = "df-draft|";

    /// <summary>What was kept: the values as <see cref="ContentEditorState.Content"/> and <see cref="ContentEditorState.Style"/> gave them.</summary>
    public sealed record Draft(DateTimeOffset SavedAt, JsonElement Content, JsonElement Style, string Snapshot);

    /// <summary>
    /// The storage key; null when there is no user, or nothing to tell this edit from another: a node has its id, a post's own
    /// values (no node id) have the post, and a node that is new and belongs to no post has neither.
    /// </summary>
    public static string? KeyOf(string? tenant, string? user, string? field, string? nodeId, string? postId, string? culture, string? group = null) =>
        string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(field) || (string.IsNullOrWhiteSpace(nodeId) && string.IsNullOrWhiteSpace(postId))
            ? null
            : string.Join('|', Prefix.TrimEnd('|'), tenant ?? "", user, field, nodeId ?? "", postId ?? "", culture ?? "", group ?? "");

    /// <summary>The values in one canonical string, to tell a change from none.</summary>
    public static string SnapshotOf(object content, object style) => JsonSerializer.Serialize(new { content, style });

    public async Task<Draft?> FindAsync(string key, string original)
    {
        if (await storage.GetAsync(key) is not { Length: > 0 } text) return null;
        try
        {
            using var doc = JsonDocument.Parse(text);
            var root = doc.RootElement;
            var savedAt = root.GetProperty("savedAt").GetDateTimeOffset();
            if (clock.GetUtcNow() - savedAt > MaxAge || savedAt > clock.GetUtcNow().AddMinutes(5)) { await storage.RemoveAsync(key); return null; }
            var draft = new Draft(savedAt, root.GetProperty("content").Clone(), root.GetProperty("style").Clone(), root.GetProperty("snapshot").GetString() ?? "");
            if (draft.Snapshot == original) { await storage.RemoveAsync(key); return null; }
            return draft;
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            await storage.RemoveAsync(key); // not ours, or damaged
            return null;
        }
    }

    /// <summary>Keeps the values, or forgets the draft when they are what was saved.</summary>
    public Task KeepAsync(string key, string original, object content, object style)
    {
        var snapshot = SnapshotOf(content, style);
        return snapshot == original
            ? storage.RemoveAsync(key)
            : storage.SetAsync(key, JsonSerializer.Serialize(new { savedAt = clock.GetUtcNow(), content, style, snapshot }));
    }

    public Task ForgetAsync(string key) => storage.RemoveAsync(key);
}
