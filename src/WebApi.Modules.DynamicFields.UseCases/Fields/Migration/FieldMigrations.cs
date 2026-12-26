using System.Text.Json;
using System.Text.Json.Nodes;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Migration;

/// <summary>
/// The two versions a migration spec is checked between: <c>to</c> is <c>draft</c> (or null: the draft, which becomes the
/// next version) or a published version's number; the spec must start from the version before it.
/// </summary>
internal sealed record MigrationTarget(FieldSnapshot From, FieldShape To, FieldSnapshot ToSnapshot, bool IsDraft)
{
    public static Result<MigrationTarget> Of(FieldDefinition? field, string key, string? to)
    {
        if (field is null) return Result<MigrationTarget>.NotFound(FieldResults.NotFoundMessage(key));
        if (to is null or "" or "draft")
        {
            if (field.LatestVersion == 0)
                return Result<MigrationTarget>.Invalid(new ValidationError("to", Texts.T(IssueCodes.MigrationFirstVersion.Text)));
            var number = field.LatestVersion + 1;
            return new MigrationTarget(field.GetVersion(field.LatestVersion)!.Snapshot, FieldShape.Of(field.Draft, number),
                Provisional(field.Key, number, field.Draft), true);
        }
        if (!int.TryParse(to, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n)
            || field.GetVersion(n) is not { } version)
            return Result<MigrationTarget>.NotFound(Texts.T("Field '{0}' version {1} is not published.", key, to));
        if (n == 1) return Result<MigrationTarget>.Invalid(new ValidationError("to", Texts.T(IssueCodes.MigrationFirstVersion.Text)));
        return new MigrationTarget(field.GetVersion(n - 1)!.Snapshot, FieldShape.Of(version.Snapshot), version.Snapshot, false);
    }

    /// <summary>The draft as the version it would be published as, for checking values only (children are not pinned).</summary>
    private static FieldSnapshot Provisional(string key, int number, FieldDraft d) =>
        new(key, number, d.Title, d.Description, d.SchemaType, d.CanBeRoot, d.Properties, d.Style,
            [.. d.Children.Select(c => new PinnedChild(c.FieldKey, 0, c.Min, c.Max, c.SchemaProperty))], d.EditorDialog, d.Groups,
            d.CanBeRoot ? d.UrlPrefix : null, FieldDialect.Uri, d.FormModes, d.DefaultFormMode, d.CanBeRoot ? d.SeoDefaults : null,
            CustomClasses: d.CustomClasses);
}

/// <summary>
/// Check a migration spec against the version it starts from and the one it leads to (<see cref="FieldMigrationRules"/>):
/// <c>POST /fields/{key}/migration/check?to=</c>. Nothing is stored.
/// </summary>
public sealed record CheckFieldMigrationQuery(string Key, FieldMigrationSpec Spec, string? To = null) : IQuery<Result<ContentReport>>;

public sealed class CheckFieldMigrationHandler(IReadRepository<FieldDefinition> fields) : IQueryHandler<CheckFieldMigrationQuery, Result<ContentReport>>
{
    public async ValueTask<Result<ContentReport>> Handle(CheckFieldMigrationQuery query, CancellationToken ct)
    {
        if (query.Spec is null) return Result<ContentReport>.Invalid(new ValidationError("spec", Texts.T("Send the migration spec.")));
        var target = MigrationTarget.Of(await fields.FirstOrDefaultAsync(new FieldDetailSpec(query.Key), ct), query.Key, query.To);
        if (!target.IsSuccess) return target.Map(_ => (ContentReport)null!);
        var t = target.Value;
        return FieldMigrationRules.Check(query.Spec, FieldShape.Of(t.From), t.To);
    }
}

/// <summary>
/// Try a migration spec on sample nodes (<see cref="MigrationDryRun"/>): the spec's check, and each sample migrated
/// (<see cref="FieldMigration.ApplyNode"/>) with the target version's checks of its values. No sample: one made from the
/// version the spec starts from, every value filled (<see cref="MigrationSamples"/>). Nothing is stored:
/// <c>POST /fields/{key}/migration/dry-run?to=</c>.
/// </summary>
public sealed record DryRunFieldMigrationQuery(string Key, MigrationDryRun Request, string? To = null) : IQuery<Result<MigrationDryRunReport>>;

public sealed class DryRunFieldMigrationHandler(IReadRepository<FieldDefinition> fields, IContentValidator validator, ITenantContext tenant)
    : IQueryHandler<DryRunFieldMigrationQuery, Result<MigrationDryRunReport>>
{
    /// <summary>The most samples in one dry run.</summary>
    public const int MaxSamples = 50;

    public async ValueTask<Result<MigrationDryRunReport>> Handle(DryRunFieldMigrationQuery query, CancellationToken ct)
    {
        if (query.Request?.Spec is not { } spec)
            return Result<MigrationDryRunReport>.Invalid(new ValidationError("spec", Texts.T("Send the migration spec.")));
        if (query.Request.Samples is { Count: > MaxSamples })
            return Result<MigrationDryRunReport>.Invalid(new ValidationError("samples", Texts.T("A dry run takes at most {0} samples.", MaxSamples)));
        var target = MigrationTarget.Of(await fields.FirstOrDefaultAsync(new FieldDetailSpec(query.Key), ct), query.Key, query.To);
        if (!target.IsSuccess) return target.Map(_ => (MigrationDryRunReport)null!);
        var t = target.Value;

        var check = FieldMigrationRules.Check(spec, FieldShape.Of(t.From), t.To);
        var samples = query.Request.Samples is { Count: > 0 } given ? given : [MigrationSamples.Of(t.From)];
        List<MigratedSample> results = [];
        foreach (var sample in samples)
        {
            if (sample is null) continue;
            var migrated = FieldMigration.ApplyNode(spec, t.ToSnapshot.Version, sample);
            // A draft's provisional snapshot is not kept in the tenant's schema cache.
            var issues = Content.Engine.ContentRules.ValidateValues(validator, t.ToSnapshot, migrated.Node.Content, migrated.Node.Style, t.IsDraft ? null : tenant.TenantId);
            results.Add(new MigratedSample(migrated.Node, Localized(migrated.Report), issues, WithdrawnAssets.Find(t.ToSnapshot, migrated.Node.Content)));
        }
        return new MigrationDryRunReport(check, results);
    }

    /// <summary>The apply function's warnings (English, from Contracts) in the request's language.</summary>
    private static MigrationReport Localized(MigrationReport report) =>
        report.Warnings.Count == 0 ? report
        : report with
        {
            Warnings = [.. report.Warnings.Select(w => IssueCodes.Find(w.Code) is { } code ? w with { Message = IssueCodes.Message(code, w.Args) } : w)]
        };
}

/// <summary>
/// A sample node of a field version for a dry run: every value filled with a value of its kind (a choice's first option,
/// a list of one), every style value with its default or first value. Deterministic, and no real data.
/// </summary>
public static class MigrationSamples
{
    public static ContentNode Of(FieldSnapshot version)
    {
        var content = new JsonObject();
        foreach (var p in version.Properties)
        {
            var value = Value(p);
            content[p.Key] = p.Multiple ? new JsonArray(value) : value;
        }
        var style = new JsonObject();
        foreach (var s in version.Style)
            if ((s.Default ?? s.Values.FirstOrDefault()) is { } v) style[s.Key] = v;
        return new ContentNode(version.Key, version.Version, JsonSerializer.SerializeToElement(content), JsonSerializer.SerializeToElement(style), [], "sample");
    }

    private static JsonNode Value(FieldProperty p) => p.Kind switch
    {
        PropertyKind.Integer => JsonValue.Create(p.Minimum is { } min ? (long)Math.Ceiling(min) : 1L),
        PropertyKind.Decimal => JsonValue.Create(p.Minimum ?? 1.5m),
        PropertyKind.Boolean => JsonValue.Create(true),
        PropertyKind.Date => JsonValue.Create("2026-01-01"),
        PropertyKind.DateTime => JsonValue.Create("2026-01-01T09:00:00+00:00"),
        PropertyKind.Url => JsonValue.Create("https://example.com/"),
        PropertyKind.Choice => JsonValue.Create(p.Options?.FirstOrDefault() ?? "sample"),
        PropertyKind.Embed => JsonValue.Create("https://www.youtube.com/watch?v=sample"),
        PropertyKind.Lookup or PropertyKind.Reference => new JsonObject { ["key"] = "sample", ["text"] = "Sample" },
        PropertyKind.Asset or PropertyKind.Keyword or PropertyKind.Term or PropertyKind.User => JsonValue.Create("sample-id"),
        _ => JsonValue.Create(p.Label is { Length: > 0 } label ? $"{label} (sample)" : "Sample")
    };
}
