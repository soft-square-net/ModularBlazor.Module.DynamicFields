using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.JsonLd;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.JsonLd;

/// <summary>
/// Google's rich-result requirements per schema.org type (<see cref="RichResults.Table"/>): the one table Module.Seo's
/// <c>rich-result-complete</c> rule and any other reader use, so no module keeps its own copy.
/// </summary>
public sealed record ListRichResultsQuery : IQuery<Result<IReadOnlyList<RichResultRequirement>>>;

public sealed class ListRichResultsHandler : IQueryHandler<ListRichResultsQuery, Result<IReadOnlyList<RichResultRequirement>>>
{
    public ValueTask<Result<IReadOnlyList<RichResultRequirement>>> Handle(ListRichResultsQuery query, CancellationToken ct) =>
        ValueTask.FromResult(Result<IReadOnlyList<RichResultRequirement>>.Success(RichResults.Table));
}

/// <summary>
/// What a post lacks for its kind's rich result (<see cref="RichResults.Check"/>): its JSON-LD is built as
/// <see cref="BuildJsonLdQuery"/> builds it, with every file and name it names counted as there
/// (<see cref="JsonLdOptions.Presence"/>), then compared with the kind's required and recommended properties. Each gap
/// names the root value that would carry it. Nothing is stored. 404 when the root's field version is not published.
/// </summary>
public sealed record CheckRichResultQuery(ContentNode Root) : IQuery<Result<RichResultReport>>;

public sealed class CheckRichResultHandler(IReadRepository<FieldDefinition> fields) : IQueryHandler<CheckRichResultQuery, Result<RichResultReport>>
{
    public async ValueTask<Result<RichResultReport>> Handle(CheckRichResultQuery query, CancellationToken ct)
    {
        if (query.Root is null) return Result<RichResultReport>.Invalid(new ValidationError("root", "Send the post's root node."));
        var resolve = await PublishedFields.ForTreeAsync(fields, query.Root, ct);
        if (resolve(query.Root.Field ?? "", query.Root.FieldVersion) is not { } root)
            return Result<RichResultReport>.NotFound($"Field '{query.Root.Field}' version {query.Root.FieldVersion} is not published.");
        // Checked as it is published: hidden values out, calculated ones computed.
        var document = JsonLdBuilder.Build(root, ContentRules.Apply(query.Root, resolve), resolve, new JsonLdOptions(Presence: true));
        return RichResults.Check(root, document.JsonLd);
    }
}
