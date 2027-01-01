using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Fields.Compare;

/// <summary>
/// One side of a comparison: <see cref="Side"/> as asked (<c>draft</c> or a number), the version it is
/// (<see cref="Number"/>; for the draft, the number it would publish as), when and by whom it was published (null for the
/// draft), its <see cref="Definition"/> (the snapshot as stored, camelCase JSON) and its <see cref="Schema"/> (the node
/// schema in the DynamicFields dialect, as <c>GET /fields/{key}/versions/{n}</c> gives it; the draft's as it would compile).
/// </summary>
public sealed record FieldCompareSide(
    string Side, int Number, bool IsDraft, DateTimeOffset? PublishedAt, string? PublishedBy, JsonElement Definition, JsonElement Schema);

/// <summary>Two sides of a field and what changed from <see cref="From"/> to <see cref="To"/> (<see cref="FieldComparison"/>).</summary>
public sealed record FieldComparisonDto(string Key, FieldCompareSide From, FieldCompareSide To, IReadOnlyList<RevisionChange> Changes);

/// <summary>
/// Compare two versions of a field (R4, read-only). <paramref name="From"/> and <paramref name="To"/>: a version number,
/// <c>draft</c>, or <c>latest</c> (also empty or 0): the newest published version.
/// </summary>
public sealed record CompareFieldVersionsQuery(string Key, string? From, string? To) : IQuery<Result<FieldComparisonDto>>;

public sealed class CompareFieldVersionsHandler(IReadRepository<FieldDefinition> fields)
    : IQueryHandler<CompareFieldVersionsQuery, Result<FieldComparisonDto>>
{
    public const string Draft = "draft";
    public const string Latest = "latest";

    public async ValueTask<Result<FieldComparisonDto>> Handle(CompareFieldVersionsQuery query, CancellationToken ct)
    {
        var field = await fields.FirstOrDefaultAsync(new FieldDetailSpec(query.Key), ct);
        if (field is null) return Result<FieldComparisonDto>.NotFound(FieldResults.NotFoundMessage(query.Key));

        if (!TryParse(query.From, out var from) || !TryParse(query.To, out var to))
            return Result<FieldComparisonDto>.Invalid(new ValidationError(TryParse(query.From, out _) ? "to" : "from",
                "A side is a version number, 'draft' or 'latest'."));

        FieldSnapshot? draft = null;
        if (from is null || to is null)
        {
            var childKeys = field.Draft.Children.Select(c => c.FieldKey).Where(k => k != field.Key).Distinct().ToList();
            var children = childKeys.Count == 0
                ? new Dictionary<string, int>()
                : (await fields.ListAsync(new FieldsByKeysSpec(childKeys), ct)).ToDictionary(c => c.Key, c => c.LatestVersion);
            draft = FieldComparison.DraftSnapshot(field, children);
        }

        var a = Side(field, from, draft, query.From);
        var b = Side(field, to, draft, query.To);
        if ((a.Error ?? b.Error) is { } error) return Result<FieldComparisonDto>.NotFound(error);

        return new FieldComparisonDto(field.Key, a.Side!, b.Side!, FieldComparison.Compare(a.Snapshot!, b.Snapshot!));
    }

    /// <summary>A side: null for the draft, 0 for the newest version, else the number.</summary>
    private static bool TryParse(string? text, out int? number)
    {
        number = 0;
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t) || string.Equals(t, Latest, StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(t, Draft, StringComparison.OrdinalIgnoreCase)) { number = null; return true; }
        if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) { number = n; return true; }
        return false;
    }

    private static (FieldCompareSide? Side, FieldSnapshot? Snapshot, string? Error) Side(FieldDefinition field, int? number, FieldSnapshot? draft, string? asked)
    {
        if (number is null)
            return (Make(Draft, draft!, true, null, null), draft, null);

        var n = number == 0 ? field.LatestVersion : number.Value;
        if (field.GetVersion(n) is not { } version)
            return (null, null, field.LatestVersion == 0
                ? $"Field '{field.Key}' has not been published: compare its draft only."
                : $"Field '{field.Key}' has no version {n} (the newest is {field.LatestVersion}).");
        return (Make(string.IsNullOrWhiteSpace(asked) ? Latest : asked.Trim().ToLowerInvariant(), version.Snapshot, false, version.PublishedAt, version.PublishedBy),
            version.Snapshot, null);
    }

    private static FieldCompareSide Make(string side, FieldSnapshot s, bool isDraft, DateTimeOffset? at, string? by) =>
        new(side, s.Version, isDraft, at, by,
            JsonSerializer.SerializeToElement(s, FieldJson.Options),
            JsonSerializer.SerializeToElement(FieldSchemaCompiler.Compile(s)));
}
