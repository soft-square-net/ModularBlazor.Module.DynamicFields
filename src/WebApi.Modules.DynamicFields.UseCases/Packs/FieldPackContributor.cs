using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Packs;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Publish;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Packs;

/// <summary>
/// The module's side of configuration packs (<see cref="IConfigurationPackContributor"/>): fields and displays.
/// <list type="bullet">
/// <item>A field or display the tenant does not have is created (and published when the file's came from a published
/// one); one that is the same is skipped; a different one with the same key is kept, unless the caller replaces it,
/// and then the pack's is saved as a draft only: nothing already published changes.</item>
/// <item>A URL prefix another published post field has, a child field that is neither here nor in the pack, a display
/// that does not fit its field, or a missing right blocks: nothing of the part is saved.</item>
/// </list>
/// </summary>
public sealed class FieldPackContributor(
    IRepository<FieldDefinition> fields,
    IReadRepository<FieldDefinition> readFields,
    IRepository<FieldDisplay> displays,
    IReadRepository<FieldDisplay> readDisplays,
    IAccessScopes access,
    TimeProvider clock,
    DisplayEvents events,
    DisplayCache cache,
    ITenantContext tenant,
    ILookupClient lookups,
    IOptions<DynamicFieldsOptions> options,
    IPackTransaction transaction) : IConfigurationPackContributor
{
    public const string ModuleKey = "dynamicfields";

    /// <summary>Who made what the platform itself installed (a tenant seed): there is no user.</summary>
    public const string SystemAuthor = DisplayOrigins.StarterAuthor;

    public string Key => ModuleKey;

    // ---- catalog ----

    public async Task<PackCatalog> ListAsync(CancellationToken ct)
    {
        if (!await access.HasPermissionAsync(DynamicFieldsPermissions.Read, ct)) return new([]);

        var items = (await readFields.ListAsync(ct)).OrderBy(f => f.Key, StringComparer.Ordinal)
            .Select(f => new PackCatalogItem(FieldPackContent.FieldType, f.Key, f.Title, f.SchemaType))
            .ToList();
        items.AddRange((await readDisplays.ListAsync(ct))
            .OrderBy(d => d.FieldKey, StringComparer.Ordinal).ThenBy(d => d.Key, StringComparer.Ordinal)
            .Select(d => new PackCatalogItem(FieldPackContent.DisplayType, $"{d.FieldKey}/{d.Key}", Title(d.Draft.Title, d.Key), d.FieldKey)));
        return new(items);
    }

    // ---- export ----

    public async Task<PackExported> ExportAsync(PackExportRequest request, CancellationToken ct)
    {
        if (!await access.HasPermissionAsync(DynamicFieldsPermissions.Read, ct))
            return new(null, [], [Texts.T("You may not read this tenant's fields.")]);

        var warnings = new List<string>();
        var fieldKeys = new Queue<string>(request.Selection.Where(s => s.Type == FieldPackContent.FieldType).Select(s => s.Key));
        var asked = request.Selection.Where(s => s.Type == FieldPackContent.DisplayType)
            .Select(s => DisplayOf(s.Key)).OfType<DisplayRef>().Distinct().ToList();

        DisplayBundle? bundle = null;
        if (asked.Count > 0)
        {
            var exported = await new ExportDisplaysHandler(readFields, readDisplays, access).Handle(new(asked), ct);
            if (!exported.IsSuccess)
                warnings.Add(Texts.T("The displays could not be exported: {0}", Why(exported.ValidationErrors, exported.Errors)));
            else
            {
                warnings.AddRange(exported.Value.Missing.Select(m => m.Reason == DisplayExportReasons.NotPublished
                    ? Texts.T("Display '{0}' of '{1}' is only a draft, which you may not read.", m.Key, m.Field)
                    : Texts.T("'{0}' has no display '{1}'.", m.Field, m.Key)));
                if (exported.Value.Bundle.Displays.Count > 0)
                {
                    bundle = exported.Value.Bundle;
                    foreach (var display in bundle.Displays) fieldKeys.Enqueue(display.Field);
                }
            }
        }

        // The chosen fields, the displays' fields, and every child field those name.
        var packed = new SortedDictionary<string, PackedField>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (fieldKeys.TryDequeue(out var key))
        {
            if (!seen.Add(key)) continue;
            if (await readFields.FirstOrDefaultAsync(new FieldDetailSpec(key), ct) is not { } field)
            {
                warnings.Add(Texts.T("There is no field '{0}' here.", key));
                continue;
            }
            var draft = field.GetVersion(field.LatestVersion) is { } latest ? DraftOf(latest.Snapshot) : field.Draft;
            packed[key] = new(key, field.LatestVersion, draft);
            foreach (var child in draft.Children) fieldKeys.Enqueue(child.FieldKey);
        }

        if (packed.Count == 0) return new(null, [], warnings);
        if (packed.Count > FieldPackContent.MaxFields)
            return new(null, [], [.. warnings, Texts.T("A pack holds at most {0} fields.", FieldPackContent.MaxFields)]);
        var content = new FieldPackContent(FieldPackContent.FormatName, FieldPackContent.CurrentVersion, [.. packed.Values], bundle);
        return new(JsonSerializer.SerializeToElement(content, FieldJson.Options), [], warnings);
    }

    // ---- plan and apply ----

    public async Task<PackPlan> PlanAsync(PackPartRequest request, CancellationToken ct)
    {
        var run = await RunAsync(request, write: false, ct);
        return new(run.Items, run.Provides, run.State.ToString());
    }

    public async Task<PackApplied> ApplyAsync(PackPartRequest request, CancellationToken ct)
    {
        var planned = await RunAsync(request, write: false, ct);
        if (planned.Blocks || !planned.Changes) return new(planned.Items, planned.Provides);
        if (!request.System && access.UserId is not { Length: > 0 })
            return new([Refused(Texts.T("Sign in first."))], []);

        Run done;
        try
        {
            done = await transaction.RunAsync(async token =>
            {
                var run = await RunAsync(request, write: true, token);
                // Something changed since the plan: give up the whole transaction.
                return run.Blocks ? throw new Blocked(run) : run;
            }, ct);
        }
        catch (Blocked blocked)
        {
            return new(blocked.Run.Items, blocked.Run.Provides);
        }

        Forget(done.Undo.CreatedFields.Select(f => f.Key).Concat(done.Undo.CreatedDisplays.Select(d => d.Field)));
        return new(done.Items, done.Provides, JsonSerializer.SerializeToElement(done.Undo, FieldJson.Options));
    }

    public async Task UndoAsync(PackUndoRequest request, CancellationToken ct)
    {
        var undo = request.Undo.Deserialize<PackUndo>(FieldJson.Options) ?? throw new ArgumentException("Not an undo token.", nameof(request));
        if (!request.System)
        {
            var needsFields = undo.CreatedFields.Count + undo.ReplacedFields.Count > 0;
            var needsDisplays = undo.CreatedDisplays.Count + undo.ReplacedDisplays.Count > 0;
            if (needsFields && !await access.HasPermissionAsync(DynamicFieldsPermissions.Manage, ct)
                || needsDisplays && !await access.HasPermissionAsync(DynamicFieldsPermissions.Displays, ct))
                throw new UnauthorizedAccessException(Texts.T("You may not undo this."));
        }

        await transaction.RunAsync(async token =>
        {
            var now = clock.GetUtcNow();
            // Each only while it is as the pack left it: what somebody changed since stays.
            foreach (var made in undo.CreatedDisplays)
            {
                if (await displays.FirstOrDefaultAsync(new DisplayByKeySpec(made.Field, made.Key), token) is not { } display
                    || display.Version != made.Version) continue;
                events.Removed(display, now);
                await displays.DeleteAsync(display, token);
            }
            foreach (var was in undo.ReplacedDisplays)
            {
                if (await displays.FirstOrDefaultAsync(new DisplayByKeySpec(was.Field, was.Key), token) is not { } display
                    || display.Version != was.Version
                    || await FieldVersions.OfAsync(readFields, was.Field, token) is not { Count: > 0 } versions) continue;
                var check = DisplayRules.Check(was.Field, was.Key, was.Draft, versions);
                if (check.HasErrors) continue;
                display.SaveDraft(check, now);
                await displays.UpdateAsync(display, token);
            }
            foreach (var made in Enumerable.Reverse(undo.CreatedFields))
            {
                if (await fields.FirstOrDefaultAsync(new FieldByKeySpec(made.Key), token) is not { } field
                    || field.Version != made.Version) continue;
                await fields.DeleteAsync(field, token);
            }
            foreach (var was in undo.ReplacedFields)
            {
                if (await fields.FirstOrDefaultAsync(new FieldByKeySpec(was.Key), token) is not { } field
                    || field.Version != was.Version) continue;
                field.EditDraft(was.Draft, now);
                await fields.UpdateAsync(field, token);
            }
            return true;
        }, ct);

        Forget(undo.CreatedFields.Select(f => f.Key)
            .Concat(undo.CreatedDisplays.Select(d => d.Field))
            .Concat(undo.ReplacedDisplays.Select(d => d.Field)));
    }

    /// <summary>
    /// The plan, and with <paramref name="write"/> the same steps saved. A field the pack makes is built (and published)
    /// in memory either way, so the plan finds what publishing would refuse and checks the pack's displays against it.
    /// </summary>
    private async Task<Run> RunAsync(PackPartRequest request, bool write, CancellationToken ct)
    {
        var run = new Run();
        if (Read(request.Content, out var content) is { } problem)
        {
            run.Items.Add(Refused(problem));
            return run;
        }
        var packed = content.Fields ?? [];
        var replace = request.Replace.ToHashSet(StringComparer.Ordinal);
        var mayManage = request.System || await access.HasPermissionAsync(DynamicFieldsPermissions.Manage, ct);
        var author = !request.System && access.UserId is { Length: > 0 } me ? me : SystemAuthor;
        var now = clock.GetUtcNow();

        var keys = packed.Select(f => f.Key)
            .Concat(packed.SelectMany(f => f.Draft.Children.Select(c => c.FieldKey)))
            .Concat(content.Displays?.Displays.Select(d => d.Field) ?? [])
            .Concat(request.Needed.Where(n => n.Type == FieldPackContent.FieldType).Select(n => n.Key))
            .Distinct(StringComparer.Ordinal).ToList();
        var here = keys.Count == 0
            ? new Dictionary<string, FieldDefinition>(StringComparer.Ordinal)
            : (await readFields.ListAsync(new FieldsByKeysSpec(keys), ct)).ToDictionary(f => f.Key, StringComparer.Ordinal);
        IReadOnlyList<FieldDefinition> published = packed.Count == 0 ? [] : await readFields.ListAsync(new PublishedFieldsSpec(), ct);

        var made = new Dictionary<string, FieldDefinition>(StringComparer.Ordinal);
        var inPack = packed.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var source in ChildrenFirst(packed))
        {
            PackItem Item(string action, string? detail = null, bool replaceable = false, bool blocks = false) =>
                new(FieldPackContent.FieldType, source.Key, action, detail, replaceable, blocks);
            PackItem Refuse(string detail) => Item(PackActions.Conflict, detail, blocks: true);

            FieldDraft draft;
            try
            {
                FieldRules.CheckKey(source.Key);
                draft = FieldRules.Check(source.Key, source.Draft);
            }
            catch (DomainException e) { run.Items.Add(Refuse(e.Message)); continue; }

            if (here.TryGetValue(source.Key, out var current))
            {
                run.State.Append(CultureInfo.InvariantCulture, $"{current.Key}={current.Version};");
                if (Same(current, draft))
                {
                    run.Items.Add(Item(PackActions.Skip,
                        source.Version > 0 && current.LatestVersion == 0 ? Texts.T("It is only a draft here; publish it to use it.") : null));
                }
                else if (!replace.Contains($"{FieldPackContent.FieldType}:{source.Key}"))
                {
                    run.Items.Add(Item(PackActions.Conflict, Texts.T("A different field has this key; this tenant's is kept."), replaceable: true));
                }
                else if (!mayManage)
                {
                    run.Items.Add(Refuse(Texts.T("You may not create or change fields.")));
                }
                else
                {
                    run.Items.Add(Item(PackActions.Update, Texts.T("It is saved as the draft; publish it to use it.")));
                    if (!write) continue;
                    var tracked = await fields.FirstOrDefaultAsync(new FieldByKeySpec(source.Key), ct) ?? throw new Blocked(run);
                    var previous = tracked.Draft;
                    tracked.EditDraft(Rebased(draft, tracked.LatestVersion), now);
                    await fields.UpdateAsync(tracked, ct);
                    run.Undo.ReplacedFields.Add(new(source.Key, tracked.Version, previous));
                }
                continue;
            }

            if (!mayManage) { run.Items.Add(Refuse(Texts.T("You may not create or change fields."))); continue; }

            var orphans = draft.Children.Select(c => c.FieldKey)
                .Where(c => c != source.Key && !here.ContainsKey(c) && !inPack.Contains(c)).ToList();
            if (orphans.Count > 0)
            {
                run.Items.Add(Refuse(Texts.T("Its child fields are neither here nor in the pack: {0}.", string.Join(", ", orphans))));
                continue;
            }

            FieldDefinition field;
            try
            {
                // A new field has no earlier version here to migrate from.
                field = FieldDefinition.Create(source.Key, draft with { Migration = null }, author, now);
                if (source.Version > 0)
                {
                    // The platform's own installs have no user to ask the catalog as; a missing lookup shows when used.
                    if (!request.System && await LookupBindings.CheckAsync(field.Draft, lookups, ct) is { Count: > 0 } errors)
                    {
                        run.Items.Add(Refuse(string.Join(" ", errors.Select(e => e.ErrorMessage))));
                        continue;
                    }
                    Publish(field, here, made, published, author, now);
                }
            }
            catch (DomainException e) { run.Items.Add(Refuse(e.Message)); continue; }

            made[source.Key] = field;
            run.Items.Add(Item(PackActions.Create, source.Version > 0 ? null : Texts.T("It stays a draft.")));
            if (!write) continue;
            await fields.AddAsync(field, ct);
            run.Undo.CreatedFields.Add(new(source.Key, field.Version));
        }

        FieldDefinition? Known(string key) => made.GetValueOrDefault(key) ?? here.GetValueOrDefault(key);

        if (content.Displays is { Displays.Count: > 0 } bundle)
        {
            await DisplaysAsync(run, request, bundle, replace, author,
                key => Known(key) is { } field ? [.. field.Versions.OrderBy(v => v.Number).Select(v => v.Snapshot)] : null, write, ct);
        }

        // What other parts can count on: this part's own fields and displays, and the ones of this tenant they asked for.
        foreach (var key in packed.Select(f => f.Key)
                     .Concat(request.Needed.Where(n => n.Type == FieldPackContent.FieldType).Select(n => n.Key))
                     .Distinct(StringComparer.Ordinal))
        {
            if (Known(key) is { } field) run.Provides.Add(new(FieldPackContent.FieldType, key, Facts(field)));
        }
        foreach (var needed in request.Needed.Where(n => n.Type == FieldPackContent.DisplayType))
        {
            if (run.Provides.Any(p => p.Type == needed.Type && p.Key == needed.Key) || DisplayOf(needed.Key) is not { } display) continue;
            if (await readDisplays.FirstOrDefaultAsync(new DisplayDetailSpec(display.Field, display.Key), ct) is not null)
                run.Provides.Add(new(FieldPackContent.DisplayType, needed.Key));
        }
        return run;
    }

    private async Task DisplaysAsync(Run run, PackPartRequest request, DisplayBundle bundle, HashSet<string> replace, string author,
        Func<string, IReadOnlyList<FieldSnapshot>?> versionsOf, bool write, CancellationToken ct)
    {
        const string prefix = FieldPackContent.DisplayType + ":";
        var chosen = replace.Where(r => r.StartsWith(prefix, StringComparison.Ordinal))
            .Select(r => DisplayOf(r[prefix.Length..])).OfType<DisplayRef>().ToList();

        // What replaced displays showed before, for the undo.
        var previous = new Dictionary<DisplayRef, DisplayDraft>();
        if (write)
            foreach (var reference in chosen)
                if (await readDisplays.FirstOrDefaultAsync(new DisplayDetailSpec(reference.Field, reference.Key), ct) is { } display)
                    previous[reference] = display.Draft;

        var result = await new DisplayImporter(displays, clock, events, cache, tenant).RunAsync(
            new ImportDisplaysCommand(bundle, DryRun: !write, Replace: chosen), author, key => Task.FromResult(versionsOf(key)), ct);
        if (!result.IsSuccess)
        {
            run.Items.Add(Refused(Texts.T("The displays cannot be read: {0}", Why(result.ValidationErrors, result.Errors))));
            return;
        }

        var may = request.System || await access.HasPermissionAsync(DynamicFieldsPermissions.Displays, ct);
        foreach (var item in result.Value.Items)
        {
            var key = $"{item.Field}/{item.Key}";
            // A write reports the saved version, so only the plan's goes into the state.
            if (!write) run.State.Append(CultureInfo.InvariantCulture, $"{key}={item.Version};");
            PackItem As(string action, string? detail = null, bool replaceable = false, bool blocks = false) =>
                new(FieldPackContent.DisplayType, key, action, detail, replaceable, blocks);

            var planned = item.Action switch
            {
                DisplayImportActions.Create => As(PackActions.Create, item.Publish ? null : Texts.T("It stays a draft.")),
                DisplayImportActions.Same => As(PackActions.Skip),
                DisplayImportActions.Keep => As(PackActions.Conflict, Texts.T("A different display has this key; this tenant's is kept."), replaceable: true),
                DisplayImportActions.Replace => As(PackActions.Update, Texts.T("It is saved as the draft; publish it to use it.")),
                _ => As(PackActions.Conflict, Texts.T("It does not fit here: {0}", item.Message), blocks: true)
            };
            if (!may && planned.Action is PackActions.Create or PackActions.Update)
                planned = As(PackActions.Conflict, Texts.T("You may not create or change displays."), blocks: true);
            run.Items.Add(planned);
            if (!planned.Blocks) run.Provides.Add(new(FieldPackContent.DisplayType, key));

            if (!write || planned.Blocks) continue;
            // After an import, item.Version is the saved display's.
            if (item.Action == DisplayImportActions.Create) run.Undo.CreatedDisplays.Add(new(item.Field, item.Key, item.Version));
            if (item.Action == DisplayImportActions.Replace && previous.TryGetValue(new(item.Field, item.Key), out var was))
                run.Undo.ReplacedDisplays.Add(new(item.Field, item.Key, item.Version, was));
        }
    }

    /// <summary>As <see cref="PublishFieldHandler"/> publishes, counting the fields the pack made before this one.</summary>
    private void Publish(FieldDefinition field, IReadOnlyDictionary<string, FieldDefinition> here,
        IReadOnlyDictionary<string, FieldDefinition> made, IReadOnlyList<FieldDefinition> published, string author, DateTimeOffset now)
    {
        var children = field.Draft.Children.Select(c => c.FieldKey).Distinct(StringComparer.Ordinal)
            .Select(c => made.GetValueOrDefault(c) ?? here.GetValueOrDefault(c))
            .OfType<FieldDefinition>()
            .Where(c => c.LatestVersion > 0)
            .ToDictionary(c => c.Key, c => c.LatestVersion, StringComparer.Ordinal);
        var all = published.Concat(made.Values.Where(f => f.LatestVersion > 0)).ToList();
        var taken = all.Select(f => f.PublishedUrlPrefix).OfType<string>().ToList();
        var index = field.Draft.Properties.Any(p => p.Index is not null)
            ? TenantIndex.Of(all, field.Key, options.Value.MaxIndexedNames)
            : null;
        field.Publish(children, author, now, taken, index);
    }

    /// <summary>What another module needs to know of a field: its published version, whether it is a post, and its values.</summary>
    private static JsonElement Facts(FieldDefinition field)
    {
        var latest = field.GetVersion(field.LatestVersion)?.Snapshot;
        return JsonSerializer.SerializeToElement(new
        {
            version = field.LatestVersion,
            title = latest?.Title ?? field.Draft.Title,
            root = latest?.CanBeRoot ?? field.Draft.CanBeRoot,
            values = (latest?.Properties ?? field.Draft.Properties).Select(p => p.Key).ToList()
        }, FieldJson.Options);
    }

    private static List<PackedField> ChildrenFirst(IReadOnlyList<PackedField> packed)
    {
        var byKey = packed.ToDictionary(f => f.Key, StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var ordered = new List<PackedField>();
        void Visit(PackedField field)
        {
            if (!seen.Add(field.Key)) return;
            foreach (var child in field.Draft.Children)
                if (byKey.TryGetValue(child.FieldKey, out var found)) Visit(found);
            ordered.Add(field);
        }
        foreach (var field in packed) Visit(field);
        return ordered;
    }

    /// <summary>Why the content cannot be read, or null. <c>{}</c> is an empty part: the module is only asked what it has.</summary>
    private static string? Read(JsonElement json, out FieldPackContent content)
    {
        content = new(FieldPackContent.FormatName, FieldPackContent.CurrentVersion);
        if (json.ValueKind == JsonValueKind.Object && !json.EnumerateObject().Any()) return null;
        FieldPackContent? read;
        try
        {
            read = json.Deserialize<FieldPackContent>(FieldJson.Options);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException)
        {
            return Texts.T("This part of the pack cannot be read: {0}", e.Message);
        }
        if (read?.Format != FieldPackContent.FormatName) return Texts.T("This is not a '{0}' file.", FieldPackContent.FormatName);
        if (read.FormatVersion is < 1 or > FieldPackContent.CurrentVersion)
            return Texts.T("Version {0} of '{1}' is not supported.", read.FormatVersion, FieldPackContent.FormatName);
        var packed = read.Fields ?? [];
        if (packed.Count > FieldPackContent.MaxFields) return Texts.T("A pack holds at most {0} fields.", FieldPackContent.MaxFields);
        if (packed.Any(f => f is null || string.IsNullOrWhiteSpace(f.Key) || f.Draft?.Properties is null || f.Draft.Children is null
                            || f.Draft.Children.Any(c => c is null || string.IsNullOrWhiteSpace(c.FieldKey))))
            return Texts.T("Each field of the pack needs its key and its draft.");
        if (packed.GroupBy(f => f.Key, StringComparer.Ordinal).Any(g => g.Count() > 1)) return Texts.T("The pack names a field twice.");
        if (read.Displays is { } bundle && ImportDisplaysHandler.Rejects(bundle) is { } refused)
            return Texts.T("The displays cannot be read: {0}", refused);
        content = read;
        return null;
    }

    private static FieldDraft DraftOf(FieldSnapshot s) => new(s.Title, s.SchemaType, s.CanBeRoot, s.Properties, s.Style,
        [.. s.Children.Select(c => new ChildRule(c.FieldKey, c.Min, c.Max, c.SchemaProperty))], s.Description, s.EditorDialog, s.Groups,
        s.UrlPrefix, s.FormModes, s.DefaultFormMode, s.SeoDefaults, s.Migration, s.CustomClasses);

    /// <summary>
    /// A pack's migration spec as this tenant's: it starts from the field's newest version here (the pack's numbers are the
    /// source tenant's); a field never published here has nothing to migrate from, so it is left out. Publishing checks it.
    /// </summary>
    internal static FieldDraft Rebased(FieldDraft draft, int latestHere) =>
        draft.Migration is not { } migration ? draft
        : latestHere == 0 ? draft with { Migration = null }
        : draft with { Migration = migration with { FromVersion = latestHere } };

    /// <summary>
    /// The draft, or the published version, is what the pack brings. The migration spec is left out: it says how values
    /// reach the version, not what the version is.
    /// </summary>
    private static bool Same(FieldDefinition field, FieldDraft incoming)
    {
        var wanted = Json(incoming with { Migration = null });
        if (Json(field.Draft with { Migration = null }) == wanted) return true;
        if (field.GetVersion(field.LatestVersion) is not { } latest) return false;
        try { return Json(FieldRules.Check(field.Key, DraftOf(latest.Snapshot)) with { Migration = null }) == wanted; }
        catch (DomainException) { return false; }
    }

    /// <summary>Compared with the object keys in order, so a language written in another order is no difference.</summary>
    private static string Json(FieldDraft draft)
    {
        return Sorted(JsonSerializer.SerializeToNode(draft, FieldJson.Options))?.ToJsonString() ?? "";

        static JsonNode? Sorted(JsonNode? value) => value switch
        {
            JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sorted(p.Value)))),
            JsonArray a => new JsonArray([.. a.Select(Sorted)]),
            _ => value?.DeepClone()
        };
    }

    private static DisplayRef? DisplayOf(string key) =>
        key.Split('/') is [{ Length: > 0 } field, { Length: > 0 } display] ? new(field, display) : null;

    private static string Title(IReadOnlyDictionary<string, string> title, string fallback) =>
        title.GetValueOrDefault(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
        ?? title.GetValueOrDefault("en") ?? title.Values.FirstOrDefault() ?? fallback;

    private static PackItem Refused(string detail) =>
        new(FieldPackContent.PartType, ModuleKey, PackActions.Conflict, detail, Blocks: true);

    private static string Why(IEnumerable<ValidationError> invalid, IEnumerable<string> errors) =>
        string.Join(" ", invalid.Select(e => e.ErrorMessage).Concat(errors));

    private void Forget(IEnumerable<string> keys)
    {
        if (tenant.TenantId is not { } id) return;
        foreach (var key in keys.Distinct(StringComparer.Ordinal)) cache.Forget(id, key);
    }

    /// <summary>One plan, or one write: what it reports, and what an undo needs.</summary>
    private sealed class Run
    {
        public List<PackItem> Items { get; } = [];
        public List<PackResource> Provides { get; } = [];
        public StringBuilder State { get; } = new();
        public PackUndo Undo { get; } = new([], [], [], []);
        public bool Blocks => Items.Any(i => i.Blocks);
        public bool Changes => Items.Any(i => i.Action is PackActions.Create or PackActions.Update);
    }

    private sealed class Blocked(Run run) : Exception
    {
        public Run Run { get; } = run;
    }
}

/// <summary>A field the undo takes back, at the row version the pack left it at.</summary>
internal sealed record FieldUndone(string Key, int Version);

internal sealed record FieldReplaced(string Key, int Version, FieldDraft Draft);

internal sealed record DisplayUndone(string Field, string Key, int Version);

internal sealed record DisplayReplaced(string Field, string Key, int Version, DisplayDraft Draft);

/// <summary>The undo token of one apply.</summary>
internal sealed record PackUndo(List<FieldUndone> CreatedFields, List<FieldReplaced> ReplacedFields,
    List<DisplayUndone> CreatedDisplays, List<DisplayReplaced> ReplacedDisplays);
