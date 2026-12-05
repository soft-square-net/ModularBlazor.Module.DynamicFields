using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;

/// <summary>The outcome of checking a content tree: valid, or every problem with its JSON Pointer.</summary>
public sealed record ContentReport(bool Valid, IReadOnlyList<ContentIssue> Issues, IReadOnlyList<ContentIssue> Warnings)
{
    /// <summary>
    /// <see cref="Issues"/> are the errors: any one makes the content invalid, and consumers refuse on them.
    /// <see cref="Warnings"/> are advice that never does, so they travel apart from the issues.
    /// </summary>
    public static ContentReport Of(IReadOnlyList<ContentIssue> issues, IReadOnlyList<ContentIssue>? warnings = null) =>
        new(issues.Count == 0, issues, warnings ?? []);
}

/// <summary>
/// Check a post's content tree (the root and every nested content) against the published field versions it names.
/// Lookup values are then checked with the modules that own their lookups, and User values with the identity
/// service (one request for the whole tree). Nothing is stored: the consumer (Contents)
/// keeps the content.
/// <para>A withdrawn file's placeholder (MD3, <see cref="WithdrawnAssets"/>) is a valid value: a warning, or with
/// <paramref name="Publish"/> (the check before a publish) an issue, since an editor must replace it first.</para>
/// </summary>
public sealed record ValidateContentQuery(ContentNode Root, bool Publish = false) : IQuery<Result<ContentReport>>;

public sealed class ValidateContentHandler(IReadRepository<FieldDefinition> fields, ILookupClient lookups, IUserNames users, IContentValidator validator, ITenantContext tenant) : IQueryHandler<ValidateContentQuery, Result<ContentReport>>
{
    public async ValueTask<Result<ContentReport>> Handle(ValidateContentQuery query, CancellationToken ct)
    {
        if (query.Root is null) return Result<ContentReport>.Invalid(new ValidationError("root", "Send the content tree's root node."));

        var resolve = await PublishedFields.ForTreeAsync(fields, query.Root, ct);
        var issues = validator.Validate(query.Root, resolve, tenant.TenantId).ToList();
        var nodes = LookupReferences.Nodes(query.Root, resolve).ToList();
        await LookupReferences.CheckAsync(nodes, lookups, issues, ct);
        await UserReferences.CheckAsync(nodes, users, issues, ct);
        var withdrawn = WithdrawnAssets.Find(query.Root, resolve);
        if (query.Publish) issues.AddRange(withdrawn);
        return ContentReport.Of(issues, query.Publish ? null : withdrawn);
    }
}
