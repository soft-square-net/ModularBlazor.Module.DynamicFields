using System.Text.Json.Nodes;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;

/// <summary>
/// The differences between two versions of a field (R4, the builder's "Compare versions"), as a short list a builder
/// reads: values added, removed, moved and changed (kind, widget and picker, <c>x-index</c>, validation, group, label),
/// style values, child rules, groups and form modes. Read-only: nothing here changes a field.
/// <para>
/// Value aspects are compared by their JSON, so an aspect added to <see cref="FieldProperty"/> later shows up as a change
/// of <see cref="ChangeArea.Value"/> without a change here; <see cref="AreaOf"/> sorts the known ones.
/// </para>
/// </summary>
public static class FieldComparison
{
    private static readonly Dictionary<string, ChangeArea> ValueAspects = new(StringComparer.Ordinal)
    {
        ["kind"] = ChangeArea.Kind,
        ["widget"] = ChangeArea.Widget,
        ["picker"] = ChangeArea.Widget,
        ["index"] = ChangeArea.Index,
        ["required"] = ChangeArea.Validation,
        ["multiple"] = ChangeArea.Validation,
        ["minLength"] = ChangeArea.Validation,
        ["maxLength"] = ChangeArea.Validation,
        ["minimum"] = ChangeArea.Validation,
        ["maximum"] = ChangeArea.Validation,
        ["options"] = ChangeArea.Validation,
        ["accept"] = ChangeArea.Validation,
        ["lookup"] = ChangeArea.Validation,
        ["reference"] = ChangeArea.Validation,
        ["embed"] = ChangeArea.Validation,
        ["rules"] = ChangeArea.Validation,
        ["group"] = ChangeArea.Group,
        ["width"] = ChangeArea.Widget,
        ["customClasses"] = ChangeArea.Style
    };

    private static readonly string[] BasicAspects = ["title", "description", "schemaType", "canBeRoot", "urlPrefix", "editorDialog", "customClasses", "dialect"];

    /// <summary>The area a value's aspect belongs to (<c>widget</c>: Widget, <c>maxLength</c>: Validation, ...).</summary>
    public static ChangeArea AreaOf(string aspect) => ValueAspects.GetValueOrDefault(aspect, ChangeArea.Value);

    /// <summary>
    /// The draft as the version it would publish (<see cref="FieldDefinition.LatestVersion"/> + 1), with each child pinned
    /// to <paramref name="childVersions"/> (the children's newest published versions; 0: not published yet), so a draft is
    /// compared and compiled like a version.
    /// </summary>
    public static FieldSnapshot DraftSnapshot(FieldDefinition field, IReadOnlyDictionary<string, int> childVersions)
    {
        ArgumentNullException.ThrowIfNull(field);
        var draft = field.Draft;
        var number = field.LatestVersion + 1;
        return new FieldSnapshot(field.Key, number, draft.Title, draft.Description, draft.SchemaType, draft.CanBeRoot,
            draft.Properties, draft.Style,
            [.. draft.Children.Select(c => new PinnedChild(c.FieldKey, c.FieldKey == field.Key ? number : childVersions.GetValueOrDefault(c.FieldKey), c.Min, c.Max, c.SchemaProperty))],
            draft.EditorDialog, draft.Groups, draft.CanBeRoot ? draft.UrlPrefix : null, FieldDialect.Uri, draft.FormModes, draft.DefaultFormMode,
            draft.CanBeRoot ? draft.SeoDefaults : null, draft.Migration, CustomClasses: draft.CustomClasses);
    }

    /// <summary>Every difference from <paramref name="from"/> to <paramref name="to"/>, in the field's reading order.</summary>
    public static IReadOnlyList<RevisionChange> Compare(FieldSnapshot from, FieldSnapshot to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        var changes = new List<RevisionChange>();

        var a = CompareJson.Object(from);
        var b = CompareJson.Object(to);
        foreach (var aspect in BasicAspects)
        {
            a.TryGetPropertyValue(aspect, out var x);
            b.TryGetPropertyValue(aspect, out var y);
            if ((CompareJson.IsEmpty(x) && CompareJson.IsEmpty(y)) || JsonNode.DeepEquals(x, y)) continue;
            changes.Add(new(ChangeArea.Basics, ChangeOp.Changed, "/" + aspect, null, aspect, CompareJson.Text(x), CompareJson.Text(y)));
        }

        Keyed(changes, "properties", from.Properties, to.Properties, p => p.Key, p => p.Label,
            (k, x, y) => Aspects(changes, $"/properties/{k}", k, x, y, AreaOf), ChangeArea.Value, ChangeArea.Order);
        Keyed(changes, "style", from.Style, to.Style, s => s.Key, s => s.Label,
            (k, x, y) => Aspects(changes, $"/style/{k}", k, x, y, _ => ChangeArea.Style), ChangeArea.Style, ChangeArea.Style);
        Keyed(changes, "children", from.Children, to.Children, c => c.FieldKey, c => c.FieldKey,
            (k, x, y) => Aspects(changes, $"/children/{k}", k, x, y, _ => ChangeArea.Child), ChangeArea.Child, ChangeArea.Child);
        Keyed(changes, "groups", from.Groups ?? [], to.Groups ?? [], g => g.Key, g => g.Label,
            (k, x, y) => Aspects(changes, $"/groups/{k}", k, x, y, _ => ChangeArea.Group), ChangeArea.Group, ChangeArea.Group);
        Keyed(changes, "formModes", from.FormModes ?? [], to.FormModes ?? [], m => m.Key, m => m.Label,
            (k, x, y) => FormModeAspects(changes, k, x, y), ChangeArea.FormMode, ChangeArea.FormMode);

        if ((from.DefaultFormMode ?? FormModes.Full) != (to.DefaultFormMode ?? FormModes.Full))
            changes.Add(new(ChangeArea.FormMode, ChangeOp.Changed, "/defaultFormMode", null, "defaultFormMode",
                CompareJson.Text(JsonValue.Create(from.DefaultFormMode ?? FormModes.Full)), CompareJson.Text(JsonValue.Create(to.DefaultFormMode ?? FormModes.Full))));
        return changes;
    }

    /// <summary>
    /// Items of one list by key: removed (label before), added (label after), changed (<paramref name="changed"/>) and
    /// moved (outside the longest common order).
    /// </summary>
    private static void Keyed<T>(List<RevisionChange> changes, string list, IReadOnlyList<T> from, IReadOnlyList<T> to,
        Func<T, string> key, Func<T, string> label, Action<string, T, T> changed, ChangeArea area, ChangeArea moveArea)
    {
        var before = from.GroupBy(key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var after = to.GroupBy(key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var moved = CompareJson.Moved([.. from.Select(key)], [.. to.Select(key)]);

        foreach (var item in from)
        {
            var k = key(item);
            if (!after.ContainsKey(k))
                changes.Add(new(area, ChangeOp.Removed, $"/{list}/{CompareJson.Escape(k)}", k, null, CompareJson.Text(JsonValue.Create(label(item))), null));
        }
        var toKeys = to.Select(key).ToList();
        foreach (var item in to)
        {
            var k = key(item);
            if (!before.TryGetValue(k, out var old))
            {
                changes.Add(new(area, ChangeOp.Added, $"/{list}/{CompareJson.Escape(k)}", k, null, null, CompareJson.Text(JsonValue.Create(label(item)))));
                continue;
            }
            if (moved.Contains(k))
                changes.Add(new(moveArea, ChangeOp.Moved, $"/{list}/{CompareJson.Escape(k)}", k, "position",
                    (from.Select(key).ToList().IndexOf(k) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    (toKeys.IndexOf(k) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            changed(CompareJson.Escape(k), old, item);
        }
    }

    private static void Aspects<T>(List<RevisionChange> changes, string path, string key, T from, T to, Func<string, ChangeArea> area)
    {
        foreach (var (aspect, x, y) in CompareJson.Differences(CompareJson.Object(from), CompareJson.Object(to), "key", "fieldKey"))
            changes.Add(new(area(aspect), ChangeOp.Changed, $"{path}/{aspect}", Unescape(key), aspect, CompareJson.Text(x), CompareJson.Text(y)));
    }

    /// <summary>A form mode's label, description, groups and style flag, then its values one by one (added, removed, widget).</summary>
    private static void FormModeAspects(List<RevisionChange> changes, string key, FormMode from, FormMode to)
    {
        var path = $"/formModes/{key}";
        foreach (var (aspect, x, y) in CompareJson.Differences(CompareJson.Object(from), CompareJson.Object(to), "key", "values", "style"))
            changes.Add(new(ChangeArea.FormMode, ChangeOp.Changed, $"{path}/{aspect}", Unescape(key), aspect, CompareJson.Text(x), CompareJson.Text(y)));
        if (from.Style != to.Style)
            changes.Add(new(ChangeArea.FormMode, ChangeOp.Changed, $"{path}/style", Unescape(key), "style",
                CompareJson.Text(JsonValue.Create(from.Style)), CompareJson.Text(JsonValue.Create(to.Style))));

        var before = from.Values.GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var after = to.Values.GroupBy(v => v.Key).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        foreach (var v in from.Values.Where(v => !after.ContainsKey(v.Key)))
            changes.Add(new(ChangeArea.FormMode, ChangeOp.Removed, $"{path}/values/{CompareJson.Escape(v.Key)}", Unescape(key), "value", CompareJson.Text(JsonValue.Create(v.Key)), null));
        foreach (var v in to.Values)
        {
            if (!before.TryGetValue(v.Key, out var old))
                changes.Add(new(ChangeArea.FormMode, ChangeOp.Added, $"{path}/values/{CompareJson.Escape(v.Key)}", Unescape(key), "value", null, CompareJson.Text(JsonValue.Create(v.Key))));
            else if (old.Widget != v.Widget)
                changes.Add(new(ChangeArea.FormMode, ChangeOp.Changed, $"{path}/values/{CompareJson.Escape(v.Key)}/widget", Unescape(key), "widget",
                    CompareJson.Text(JsonValue.Create(old.Widget)), CompareJson.Text(JsonValue.Create(v.Widget))));
        }
        var moved = CompareJson.Moved([.. from.Values.Select(v => v.Key)], [.. to.Values.Select(v => v.Key)]);
        foreach (var k in to.Values.Select(v => v.Key).Where(moved.Contains))
            changes.Add(new(ChangeArea.FormMode, ChangeOp.Moved, $"{path}/values/{CompareJson.Escape(k)}", Unescape(key), "value", null, CompareJson.Text(JsonValue.Create(k))));
    }

    private static string Unescape(string key) => key.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal);
}
