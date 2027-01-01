using System.Globalization;
using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.Comparison;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Displays;

/// <summary>
/// One side of a display comparison: <see cref="Side"/> as asked (<c>draft</c> or a number), the revision it is (0: the
/// draft), when and by whom it was published (null for the draft) and its <see cref="Definition"/>: <c>{ title, fits, trees }</c>.
/// </summary>
public sealed record DisplayCompareSide(
    string Side, int Revision, bool IsDraft, DateTimeOffset? PublishedAt, string? PublishedBy, JsonElement Definition);

/// <summary>Two sides of a display and what changed from <see cref="From"/> to <see cref="To"/> (<see cref="DisplayComparison"/>).</summary>
public sealed record DisplayComparisonDto(string Field, string Key, DisplayCompareSide From, DisplayCompareSide To, IReadOnlyList<RevisionChange> Changes);

/// <summary>
/// Compare two revisions of a display (R4, read-only). <paramref name="From"/> and <paramref name="To"/>: a revision
/// number, <c>draft</c>, or <c>latest</c> (also empty or 0): the newest published revision.
/// </summary>
public sealed record CompareDisplayRevisionsQuery(string Field, string Key, string? From, string? To) : IQuery<Result<DisplayComparisonDto>>;

public sealed class CompareDisplayRevisionsHandler(IReadRepository<FieldDisplay> displays)
    : IQueryHandler<CompareDisplayRevisionsQuery, Result<DisplayComparisonDto>>
{
    public async ValueTask<Result<DisplayComparisonDto>> Handle(CompareDisplayRevisionsQuery query, CancellationToken ct)
    {
        if (await displays.FirstOrDefaultAsync(new DisplayDetailSpec(query.Field, query.Key), ct) is not { } display)
            return Result<DisplayComparisonDto>.NotFound(DisplayResults.NotFoundMessage(query.Field, query.Key));

        var a = Side(display, query.From, "from");
        var b = Side(display, query.To, "to");
        if ((a.Invalid ?? b.Invalid) is { } invalid) return Result<DisplayComparisonDto>.Invalid(invalid);
        if ((a.Missing ?? b.Missing) is { } missing) return Result<DisplayComparisonDto>.NotFound(missing);

        return new DisplayComparisonDto(display.FieldKey, display.Key, a.Side!, b.Side!, DisplayComparison.Compare(a.Data!, b.Data!));
    }

    private static (DisplayCompareSide? Side, DisplaySide? Data, ValidationError? Invalid, string? Missing) Side(FieldDisplay display, string? asked, string name)
    {
        var t = asked?.Trim() ?? "";
        if (string.Equals(t, "draft", StringComparison.OrdinalIgnoreCase))
        {
            var draft = DisplaySide.Of(display.Draft);
            return (new("draft", 0, true, null, null, Definition(draft)), draft, null, null);
        }

        int number;
        if (t.Length == 0 || string.Equals(t, "latest", StringComparison.OrdinalIgnoreCase)) number = display.LatestRevision;
        else if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var n)) number = n == 0 ? display.LatestRevision : n;
        else return (null, null, new ValidationError(name, "A side is a revision number, 'draft' or 'latest'."), null);

        if (display.GetRevision(number) is not { } revision)
            return (null, null, null, display.LatestRevision == 0
                ? $"Display '{display.Key}' of '{display.FieldKey}' is not published yet: compare its draft only."
                : $"Display '{display.Key}' of '{display.FieldKey}' has no revision {number} (the newest is {display.LatestRevision}).");
        var side = DisplaySide.Of(revision.Snapshot);
        return (new(t.Length == 0 ? "latest" : t.ToLowerInvariant(), revision.Number, false, revision.PublishedAt, revision.PublishedBy, Definition(side)),
            side, null, null);
    }

    private static JsonElement Definition(DisplaySide side) => JsonSerializer.SerializeToElement(side, DisplayJson.Options);
}
