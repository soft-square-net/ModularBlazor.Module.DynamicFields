using System.Text.Json;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// Displays as one portable, versioned file part (<c>dynamicfields.displays</c> v1): ContentDesigner's design files carry
/// one, and configuration packs will. Displays are named by field and display key, never by a database id.
/// </summary>
/// <param name="Format">Always <see cref="FormatName"/>.</param>
/// <param name="FormatVersion">The version of this shape; a newer one than <see cref="CurrentVersion"/> is refused.</param>
public sealed record DisplayBundle(string Format, int FormatVersion, IReadOnlyList<BundledDisplay> Displays)
{
    public const string FormatName = "dynamicfields.displays";
    public const int CurrentVersion = 1;

    /// <summary>The most displays in one bundle.</summary>
    public const int MaxDisplays = 200;

    public static DisplayBundle Of(IReadOnlyList<BundledDisplay> displays) => new(FormatName, CurrentVersion, displays);
}

/// <summary>
/// One display in a bundle: the published revision it came from (<see cref="Revision"/>; 0: it was only a draft), its
/// title per language, the field versions it fits, and its trees.
/// </summary>
public sealed record BundledDisplay(string Field, string Key, int Revision, IReadOnlyDictionary<string, string> Title, string? Fits, DisplayTrees Trees);

/// <summary>A display named by field and key.</summary>
public sealed record DisplayRef(string Field, string Key);

/// <summary>A display asked for that the export leaves out, and why (<see cref="DisplayExportReasons"/>).</summary>
public sealed record MissingDisplay(string Field, string Key, string Reason);

public static class DisplayExportReasons
{
    /// <summary>The field has no display by that key (renderers use its starter layout).</summary>
    public const string NotFound = "not-found";

    /// <summary>The display is only a draft, and the caller may not read drafts.</summary>
    public const string NotPublished = "not-published";
}

/// <summary>The bundle, and what was asked for and is not in it.</summary>
public sealed record DisplayExport(DisplayBundle Bundle, IReadOnlyList<MissingDisplay> Missing);

// ---- POST /displays/export ----

/// <summary>
/// The displays asked for, and the child displays their <c>children</c> nodes name, as a <see cref="DisplayBundle"/>: each
/// one's newest published revision, or its draft when it was never published (callers with <c>dynamicfields.displays</c> only).
/// </summary>
public sealed record ExportDisplaysQuery(IReadOnlyList<DisplayRef> Items) : IQuery<Result<DisplayExport>>;

public sealed class ExportDisplaysHandler(IReadRepository<FieldDefinition> fields, IReadRepository<FieldDisplay> displays, IAccessScopes access)
    : IQueryHandler<ExportDisplaysQuery, Result<DisplayExport>>
{
    public async ValueTask<Result<DisplayExport>> Handle(ExportDisplaysQuery query, CancellationToken ct)
    {
        var items = query.Items ?? [];
        if (items.Count > DisplayBundle.MaxDisplays)
            return Result<DisplayExport>.Invalid(new ValidationError("items", $"At most {DisplayBundle.MaxDisplays} displays at once."));
        if (items.Any(i => i is null || string.IsNullOrWhiteSpace(i.Field) || string.IsNullOrWhiteSpace(i.Key)))
            return Result<DisplayExport>.Invalid(new ValidationError("items", "Each item names a field and a display key."));

        var drafts = await access.HasPermissionAsync(DynamicFieldsPermissions.Displays, ct);
        var queue = new Queue<DisplayRef>(items.Select(i => new DisplayRef(i.Field.Trim(), i.Key.Trim())));
        var seen = new HashSet<DisplayRef>(queue);
        var loaded = new Dictionary<string, IReadOnlyList<FieldDisplay>>(StringComparer.Ordinal);
        var versions = new Dictionary<string, IReadOnlyList<FieldSnapshot>>(StringComparer.Ordinal);
        var found = new List<BundledDisplay>();
        var missing = new List<MissingDisplay>();

        while (queue.TryDequeue(out var item))
        {
            if (!loaded.TryGetValue(item.Field, out var ofField))
                loaded[item.Field] = ofField = await displays.ListAsync(new DisplaysOfFieldSpec(item.Field), ct);
            if (ofField.FirstOrDefault(d => d.Key == item.Key) is not { } display)
            {
                missing.Add(new(item.Field, item.Key, DisplayExportReasons.NotFound));
                continue;
            }
            BundledDisplay bundled;
            if (display.Published?.Snapshot is { } published)
                bundled = new(item.Field, item.Key, published.Revision, published.Title, published.Fits, published.Trees);
            else if (drafts)
                bundled = new(item.Field, item.Key, 0, display.Draft.Title, display.Draft.Fits, display.Draft.Trees);
            else
            {
                missing.Add(new(item.Field, item.Key, DisplayExportReasons.NotPublished));
                continue;
            }
            if (found.Count == DisplayBundle.MaxDisplays)
                return Result<DisplayExport>.Invalid(new ValidationError("items",
                    $"These displays and the ones they use are more than {DisplayBundle.MaxDisplays}; export fewer at once."));
            found.Add(bundled);

            if (!versions.TryGetValue(item.Field, out var fieldVersions))
                versions[item.Field] = fieldVersions = await FieldVersions.OfAsync(fields, item.Field, ct) ?? [];
            var childFields = fieldVersions.Count == 0 ? [] : fieldVersions[^1].Children.Select(c => c.FieldKey).ToList();
            foreach (var child in References(bundled.Trees, childFields))
                if (seen.Add(child)) queue.Enqueue(child);
        }

        // A child field's missing 'default' display is normal (its starter layout), so it is not reported.
        var asked = items.Select(i => new DisplayRef(i.Field.Trim(), i.Key.Trim())).ToHashSet();
        missing.RemoveAll(m => m.Reason == DisplayExportReasons.NotFound && m.Key == "default" && !asked.Contains(new(m.Field, m.Key)));
        return new DisplayExport(
            DisplayBundle.Of([.. found.OrderBy(d => d.Field, StringComparer.Ordinal).ThenBy(d => d.Key, StringComparer.Ordinal)]), missing);
    }

    /// <summary>The child displays a display's trees name (a <c>children</c> node's <c>displays</c> and <c>default</c>).</summary>
    internal static IEnumerable<DisplayRef> References(DisplayTrees trees, IReadOnlyList<string> childFields)
    {
        var stack = new Stack<DisplayNode>(new[] { trees.Default, trees.Mobile, trees.Tablet, trees.Desktop, trees.Amp }.OfType<DisplayNode>());
        while (stack.TryPop(out var node))
        {
            foreach (var child in node.Nodes ?? []) stack.Push(child);
            foreach (var (field, key) in node.Displays ?? new Dictionary<string, string>())
                yield return new(field, key);
            if (node.Default is not { Length: > 0 } fallback) continue;
            var shown = node.Only ?? [.. childFields.Concat(node.First ?? []).Distinct(StringComparer.Ordinal).Except(node.Except ?? [])];
            foreach (var field in shown)
                if (node.Displays?.ContainsKey(field) != true) yield return new(field, fallback);
        }
    }
}

// ---- POST /displays/import ----

/// <summary>What an import does with one display (<see cref="DisplayImportItem.Action"/>).</summary>
public static class DisplayImportActions
{
    /// <summary>The field has no display by that key: it is made (and published, when the file's came from a revision).</summary>
    public const string Create = "create";

    /// <summary>This tenant's display shows the same already: nothing to do.</summary>
    public const string Same = "same";

    /// <summary>A collision: the key is taken by a different display, which is kept unless the caller asks to replace it.</summary>
    public const string Keep = "keep";

    /// <summary>A collision the caller chose to replace: the file's display becomes the draft (nothing is published).</summary>
    public const string Replace = "replace";

    /// <summary>It can't be imported here (no such field, or it does not fit it): it is left out.</summary>
    public const string Blocked = "blocked";
}

/// <summary>
/// One display of an import. <see cref="Version"/> is this tenant's display before the import (-1: none), to send back as
/// the expected version; after an import it is the saved display's. <see cref="Publish"/>: a created display is published.
/// <see cref="Collision"/>: the key is taken by a different display.
/// </summary>
public sealed record DisplayImportItem(string Field, string Key, string Action, int Version, bool Publish = false, bool Collision = false,
    string? Message = null);

/// <summary>The plan (<see cref="Applied"/> false) or what was done.</summary>
public sealed record DisplayImportResult(bool Applied, IReadOnlyList<DisplayImportItem> Items);

/// <summary>The version the caller's preview showed for a display (-1: none).</summary>
public sealed record ExpectedDisplay(string Field, string Key, int Version);

/// <summary>
/// Import a bundle's displays, all in one save or none. <paramref name="DryRun"/> only reports the plan.
/// <paramref name="Replace"/> names the colliding displays to take from the file (as drafts); the others are kept.
/// <paramref name="Expected"/>: the versions the preview showed; a display changed since refuses the whole import (409).
/// </summary>
public sealed record ImportDisplaysCommand(DisplayBundle Bundle, bool DryRun = false, IReadOnlyList<DisplayRef>? Replace = null,
    IReadOnlyList<ExpectedDisplay>? Expected = null, bool Amp = true) : ICommand<Result<DisplayImportResult>>;

public sealed class ImportDisplaysHandler(IReadRepository<FieldDefinition> fields, IRepository<FieldDisplay> displays, IAccessScopes access,
    TimeProvider clock, DisplayEvents events, DisplayCache cache, ITenantContext tenant) : ICommandHandler<ImportDisplaysCommand, Result<DisplayImportResult>>
{
    public async ValueTask<Result<DisplayImportResult>> Handle(ImportDisplaysCommand command, CancellationToken ct)
    {
        if (access.UserId is not { Length: > 0 } me) return Result<DisplayImportResult>.Unauthorized("Sign in first.");
        var importer = new DisplayImporter(displays, clock, events, cache, tenant);
        return await importer.RunAsync(command, me, key => FieldVersions.OfAsync(fields, key, ct), ct);
    }

    /// <summary>Why the bundle cannot be read at all, or null.</summary>
    internal static string? Rejects(DisplayBundle? bundle)
    {
        if (bundle is null || bundle.Format != DisplayBundle.FormatName) return $"This is not a '{DisplayBundle.FormatName}' bundle.";
        if (bundle.FormatVersion is < 1 or > DisplayBundle.CurrentVersion)
            return $"Version {bundle.FormatVersion} of '{DisplayBundle.FormatName}' is not supported (up to {DisplayBundle.CurrentVersion}).";
        if (bundle.Displays is null) return "The bundle has no displays list.";
        if (bundle.Displays.Count > DisplayBundle.MaxDisplays) return $"A bundle holds at most {DisplayBundle.MaxDisplays} displays.";
        if (bundle.Displays.Any(d => d is null || string.IsNullOrWhiteSpace(d.Field) || !DisplayRules.IsKey(d.Key) || d.Title is null || d.Trees?.Default is null))
            return "Each display names its field and key, and has a title and a Default tree.";
        if (bundle.Displays.GroupBy(d => (d.Field, d.Key)).Any(g => g.Count() > 1)) return "The bundle names a display twice.";
        return null;
    }
}

/// <summary>
/// The import itself, for <see cref="ImportDisplaysCommand"/> and configuration packs, which check the caller first and
/// say where a field's versions come from (a pack's plan includes the fields it would create).
/// </summary>
internal sealed class DisplayImporter(IRepository<FieldDisplay> displays, TimeProvider clock, DisplayEvents events, DisplayCache cache,
    ITenantContext tenant)
{
    public async Task<Result<DisplayImportResult>> RunAsync(ImportDisplaysCommand command, string me,
        Func<string, Task<IReadOnlyList<FieldSnapshot>?>> versionsOf, CancellationToken ct)
    {
        if (ImportDisplaysHandler.Rejects(command.Bundle) is { } refused) return Result<DisplayImportResult>.Invalid(new ValidationError("bundle", refused));

        var replace = (command.Replace ?? []).ToHashSet();
        var expected = (command.Expected ?? []).GroupBy(e => new DisplayRef(e.Field, e.Key)).ToDictionary(g => g.Key, g => g.First().Version);
        var now = clock.GetUtcNow();
        var items = new List<DisplayImportItem>();
        var added = new List<(FieldDisplay Display, int Item)>();
        var changed = new List<(FieldDisplay Display, int Item)>();

        foreach (var group in command.Bundle.Displays.GroupBy(d => d.Field, StringComparer.Ordinal))
        {
            var versions = await versionsOf(group.Key);
            var count = versions is null ? 0 : await displays.CountAsync(new DisplayCountSpec(group.Key), ct);
            foreach (var source in group)
            {
                // Read tracked only to change it: a dry run changes nothing.
                var display = versions is null ? null : await displays.FirstOrDefaultAsync(new DisplayByKeySpec(source.Field, source.Key), ct);
                var current = display?.Version ?? -1;
                var reference = new DisplayRef(source.Field, source.Key);
                if (!command.DryRun && expected.TryGetValue(reference, out var seen) && seen != current)
                    return Result<DisplayImportResult>.Conflict(
                        $"Display '{source.Key}' of '{source.Field}' changed since the preview; preview the import again.");

                DisplayImportItem Blocked(string message) =>
                    new(source.Field, source.Key, DisplayImportActions.Blocked, current, Message: message);

                if (versions is null) { items.Add(Blocked($"There is no field '{source.Field}' here.")); continue; }
                if (versions.Count == 0) { items.Add(Blocked($"Field '{source.Field}' has no published version here.")); continue; }

                var (check, note) = Check(source, versions, command.Amp);
                if (check.HasErrors) { items.Add(Blocked(string.Join("; ", check.Errors))); continue; }

                if (display is null)
                {
                    if (count >= DisplayRules.MaxDisplaysPerField)
                    {
                        items.Add(Blocked($"Field '{source.Field}' has {DisplayRules.MaxDisplaysPerField} displays, the most it can have."));
                        continue;
                    }
                    count++;
                    var publish = false;
                    DisplayCheck? publishing = null;
                    if (source.Revision > 0)
                    {
                        publishing = DisplayRules.Check(source.Field, source.Key, check.Draft, versions, publishing: true, amp: command.Amp);
                        publish = !publishing.HasErrors;
                        if (!publish) note = Join(note, "It stays a draft: " + string.Join("; ", publishing.Errors));
                    }
                    if (!command.DryRun)
                    {
                        var created = FieldDisplay.Create(check, me, now);
                        if (publish) events.Published(created.Publish(publishing!, me, now).Snapshot, now);
                        added.Add((created, items.Count));
                    }
                    items.Add(new(source.Field, source.Key, DisplayImportActions.Create, current, publish, Message: note));
                    continue;
                }

                if (Same(display, check.Draft))
                {
                    items.Add(new(source.Field, source.Key, DisplayImportActions.Same, current));
                }
                else if (!replace.Contains(reference))
                {
                    items.Add(new(source.Field, source.Key, DisplayImportActions.Keep, current, Collision: true,
                        Message: "A different display has this key; it is kept."));
                }
                else
                {
                    if (!command.DryRun)
                    {
                        display.SaveDraft(check, now);
                        changed.Add((display, items.Count));
                    }
                    items.Add(new(source.Field, source.Key, DisplayImportActions.Replace, current, Collision: true,
                        Message: Join(note, display.HasDraftChanges && command.DryRun
                            ? "Its unpublished draft changes are overwritten; publish it to show the imported one."
                            : "It is saved as the draft; publish it to show it.")));
                }
            }
        }

        if (command.DryRun) return new DisplayImportResult(false, items);

        // One save, so the whole import is stored or nothing is (new rows and the tracked changed ones together).
        if (added.Count > 0) await displays.AddRangeAsync(added.Select(a => a.Display), ct);
        else if (changed.Count > 0) await displays.UpdateRangeAsync(changed.Select(c => c.Display), ct);

        foreach (var (display, item) in added.Concat(changed))
            items[item] = items[item] with { Version = display.Version };
        if (tenant.TenantId is { } id)
            foreach (var field in added.Select(a => a.Display.FieldKey).Distinct()) cache.Forget(id, field);
        return new DisplayImportResult(true, items);
    }

    /// <summary>
    /// The display checked against this tenant's field: with the file's version range, else (this tenant numbers the
    /// field's versions differently) from this field's newest version on.
    /// </summary>
    private static (DisplayCheck Check, string? Note) Check(BundledDisplay source, IReadOnlyList<FieldSnapshot> versions, bool amp)
    {
        var check = DisplayRules.Check(source.Field, source.Key, new DisplayDraft(source.Title, source.Trees, source.Fits), versions, amp: amp);
        if (!check.HasErrors || source.Fits is null) return (check, null);
        var latest = DisplayRules.Check(source.Field, source.Key, new DisplayDraft(source.Title, source.Trees), versions, amp: amp);
        return latest.HasErrors ? (check, null) : (latest, $"It now fits {latest.Draft.Fits} (the file said {source.Fits}).");
    }

    /// <summary>The published revision (or, never published, the draft) has the same title and trees.</summary>
    private static bool Same(FieldDisplay display, DisplayDraft incoming)
    {
        var (title, trees) = display.Published?.Snapshot is { } published
            ? (published.Title, published.Trees)
            : (display.Draft.Title, display.Draft.Trees);
        return Json(title, trees) == Json(incoming.Title, incoming.Trees)
            || (display.HasDraftChanges && Json(display.Draft.Title, display.Draft.Trees) == Json(incoming.Title, incoming.Trees));
    }

    /// <summary>Compared with the object keys in order, so a language or a token written in another order is no difference.</summary>
    private static string Json(IReadOnlyDictionary<string, string> title, DisplayTrees trees)
    {
        var node = JsonSerializer.SerializeToNode(new { title, trees }, DisplayJson.Options);
        return Sorted(node)?.ToJsonString() ?? "";

        static System.Text.Json.Nodes.JsonNode? Sorted(System.Text.Json.Nodes.JsonNode? value) => value switch
        {
            System.Text.Json.Nodes.JsonObject o => new System.Text.Json.Nodes.JsonObject(
                o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
            System.Text.Json.Nodes.JsonArray a => new System.Text.Json.Nodes.JsonArray([.. a.Select(Sorted)]),
            _ => value?.DeepClone()
        };
    }

    private static string? Join(string? first, string second) => first is null ? second : first + " " + second;
}
