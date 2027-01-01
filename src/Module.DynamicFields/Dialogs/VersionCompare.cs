using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Client;

namespace soft.square.net.Module.DynamicFields.Dialogs;

/// <summary>One choice in a side picker: its value for the API (<c>draft</c> or a number), and what the reader sees.</summary>
public sealed record CompareChoice(string Value, int Number, bool IsDraft, DateTimeOffset? At, string? By);

/// <summary>The changes of one area, in the order the API gave them, with how many of each kind.</summary>
public sealed record CompareGroup(ChangeArea Area, IReadOnlyList<RevisionChange> Changes)
{
    public int Count(ChangeOp op) => Changes.Count(c => c.Op == op);
}

/// <summary>
/// The compare-versions window's state (R4), apart from its markup so it can be tested: the sides there are, the two
/// chosen, the changes grouped by area and the JSON each side shows in the Raw tab. One window compares either a field's
/// versions (and its draft) or one display's revisions (and its draft). Read-only: nothing here restores anything.
/// </summary>
public sealed class VersionCompare(string field, string? display)
{
    public const string Draft = "draft";

    /// <summary>The order areas are shown in: what readers ask about first.</summary>
    public static readonly ChangeArea[] AreaOrder =
    [
        ChangeArea.Basics, ChangeArea.Value, ChangeArea.Kind, ChangeArea.Widget, ChangeArea.Index, ChangeArea.Validation,
        ChangeArea.Group, ChangeArea.Order, ChangeArea.Style, ChangeArea.Child, ChangeArea.FormMode, ChangeArea.View, ChangeArea.Node
    ];

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Field { get; } = field;
    public string? Display { get; } = display;
    public bool IsDisplay => Display is not null;

    public IReadOnlyList<CompareChoice> Choices { get; private set; } = [];
    public string From { get; set; } = Draft;
    public string To { get; set; } = Draft;

    /// <summary>The sides last compared (the pickers may have changed since).</summary>
    public string? ComparedFrom { get; private set; }
    public string? ComparedTo { get; private set; }

    public IReadOnlyList<RevisionChange> Changes { get; private set; } = [];
    public IReadOnlyList<CompareGroup> Groups { get; private set; } = [];

    /// <summary>The Raw tab's texts: each side's definition, and for a field each side's node schema.</summary>
    public string? FromDefinition { get; private set; }
    public string? ToDefinition { get; private set; }
    public string? FromSchema { get; private set; }
    public string? ToSchema { get; private set; }

    /// <summary>The sides there are (newest first, the draft on top), and the two to compare first.</summary>
    public async Task LoadAsync(IDynamicFieldsClient api, string? from, string? to, CancellationToken ct = default)
    {
        int latest;
        bool draftChanges;
        if (Display is { } key)
        {
            var d = await api.GetDisplayAsync(Field, key, null, true, ct);
            latest = d.LatestRevision;
            draftChanges = d.HasDraftChanges || d.LatestRevision == 0;
            Choices = [new(Draft, 0, true, null, null), .. d.Revisions.OrderByDescending(r => r.Number).Select(r => new CompareChoice(Text(r.Number), r.Number, false, r.PublishedAt, r.PublishedBy))];
        }
        else
        {
            var f = await api.GetFieldAsync(Field, ct);
            latest = f.LatestVersion;
            draftChanges = f.HasDraftChanges || f.LatestVersion == 0;
            Choices = [new(Draft, f.LatestVersion + 1, true, null, null), .. f.Versions.OrderByDescending(v => v.Number).Select(v => new CompareChoice(Text(v.Number), v.Number, false, v.PublishedAt, v.PublishedBy))];
        }
        (From, To) = DefaultSides(latest, draftChanges);
        if (Known(from)) From = from!.Trim().ToLowerInvariant();
        if (Known(to)) To = to!.Trim().ToLowerInvariant();
        if (from is "latest" && latest > 0) From = Text(latest);
        if (to is "latest" && latest > 0) To = Text(latest);
    }

    /// <summary>
    /// The first pair to show: the draft against the newest version when the draft has changes, else the newest
    /// version against the one before it; a field never published has its draft only.
    /// </summary>
    public static (string From, string To) DefaultSides(int latest, bool draftChanges) =>
        latest == 0 ? (Draft, Draft)
        : draftChanges ? (Text(latest), Draft)
        : latest > 1 ? (Text(latest - 1), Text(latest))
        : (Text(latest), Draft);

    /// <summary>Asks the API for the changes between the two sides chosen.</summary>
    public async Task CompareAsync(IDynamicFieldsClient api, CancellationToken ct = default)
    {
        IReadOnlyList<RevisionChange> changes;
        if (Display is { } key)
        {
            var c = await api.CompareDisplayRevisionsAsync(Field, key, From, To, ct);
            changes = c.Changes;
            FromDefinition = Indent(c.From.Definition);
            ToDefinition = Indent(c.To.Definition);
            FromSchema = ToSchema = null;
        }
        else
        {
            var c = await api.CompareFieldVersionsAsync(Field, From, To, ct);
            changes = c.Changes;
            FromDefinition = Indent(c.From.Definition);
            ToDefinition = Indent(c.To.Definition);
            FromSchema = Indent(c.From.Schema);
            ToSchema = Indent(c.To.Schema);
        }
        Changes = changes;
        Groups = Group(changes);
        ComparedFrom = From;
        ComparedTo = To;
    }

    /// <summary>Changes by area, in <see cref="AreaOrder"/>, areas without changes left out.</summary>
    public static IReadOnlyList<CompareGroup> Group(IEnumerable<RevisionChange> changes)
    {
        var list = changes.ToList();
        return [.. AreaOrder.Select(a => new CompareGroup(a, [.. list.Where(c => c.Area == a)])).Where(g => g.Changes.Count > 0)];
    }

    /// <summary>The device a node or view change is in (<c>/trees/mobile/…</c>: mobile), else null.</summary>
    public static string? ViewOf(RevisionChange change)
    {
        var parts = change.Path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 && parts[0] == "trees" ? parts[1] : null;
    }

    /// <summary>JSON indented for Monaco, Arabic as it is.</summary>
    public static string Indent(JsonElement element) =>
        element.ValueKind is JsonValueKind.Undefined ? "" : JsonSerializer.Serialize(element, Pretty);

    /// <summary>A change's value for a reader: a JSON string unquoted, anything else as compact JSON, cut at 200 characters.</summary>
    public static string Short(string? json)
    {
        if (string.IsNullOrEmpty(json)) return "—";
        var text = json;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.String) text = doc.RootElement.GetString() ?? "";
            else if (doc.RootElement.ValueKind == JsonValueKind.Null) return "—";
        }
        catch (JsonException) { }
        return text.Length > 200 ? text[..199] + "…" : text;
    }

    public CompareChoice? Choice(string? value) => Choices.FirstOrDefault(c => c.Value == value);

    private bool Known(string? value) => value is not null && Choices.Any(c => c.Value == value.Trim().ToLowerInvariant());

    private static string Text(int n) => n.ToString(CultureInfo.InvariantCulture);
}
