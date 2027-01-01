using System.Collections.Concurrent;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>
/// The live link between the field builder and its preview window (<c>Module.DynamicFields/field-preview</c>). Dialog
/// parameters travel as JSON once, at opening; the draft changes all the time, so the builder opens a session here,
/// passes its id to the window, and publishes each change of the draft to it. Both run in the same module, in the same
/// browser tab; a session ends when the builder closes it (leaving the page, or closing the preview).
/// </summary>
public static class FieldPreviewHub
{
    private static readonly ConcurrentDictionary<string, FieldPreviewSession> Sessions = new(StringComparer.Ordinal);

    /// <summary>A new session for one builder page.</summary>
    public static FieldPreviewSession Open()
    {
        var session = new FieldPreviewSession(Guid.NewGuid().ToString("n"));
        Sessions[session.Id] = session;
        return session;
    }

    /// <summary>The session the window was opened for, or null when the builder has closed it.</summary>
    public static FieldPreviewSession? Find(string? id) => id is not null && Sessions.TryGetValue(id, out var s) ? s : null;

    public static void Close(FieldPreviewSession session)
    {
        Sessions.TryRemove(session.Id, out _);
        session.End();
    }

    /// <summary>How many sessions are open (tests).</summary>
    public static int Count => Sessions.Count;
}

/// <summary>
/// One builder's draft as the preview shows it: the unsaved draft as version 0 (<see cref="Snapshot"/>) and as the API's
/// draft (<see cref="Draft"/>, for the JSON-LD), raised as <see cref="Changed"/> each time it changes.
/// </summary>
public sealed class FieldPreviewSession(string id)
{
    public string Id { get; } = id;
    public FieldSnapshot? Snapshot { get; private set; }
    public FieldDraft? Draft { get; private set; }
    public bool Ended { get; private set; }

    /// <summary>The draft changed, or the session ended.</summary>
    public event Action? Changed;

    /// <summary>Publishes the draft as it is now (the builder calls it when the draft's signature changes).</summary>
    public void Publish(FieldSnapshot snapshot, FieldDraft draft)
    {
        Snapshot = snapshot;
        Draft = draft;
        Changed?.Invoke();
    }

    internal void End()
    {
        Ended = true;
        Changed?.Invoke();
    }
}
