using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;

/// <summary>
/// Check a post's content tree (the root and every nested content) against the published field versions it names.
/// Lookup values are then checked with the modules that own their lookups, and User values with the identity
/// service (one request for the whole tree); Embed values against the providers the field and the tenant allow. Nothing is stored: the consumer (Contents)
/// keeps the content.
/// <para>A withdrawn file's placeholder (MD3, <see cref="WithdrawnAssets"/>) is a valid value: a warning, or with
/// <paramref name="Publish"/> (the check before a publish) an issue, since an editor must replace it first.</para>
/// </summary>
public sealed record ValidateContentQuery(ContentNode Root, bool Publish = false,
    IReadOnlyDictionary<string, ContentFile>? Files = null) : IQuery<Result<ContentReport>>;

public sealed class ValidateContentHandler(IReadRepository<FieldDefinition> fields, ILookupClient lookups, IUserNames users, IContentValidator validator, ITenantContext tenant, EmbedPolicy? embeds = null) : IQueryHandler<ValidateContentQuery, Result<ContentReport>>
{
    public async ValueTask<Result<ContentReport>> Handle(ValidateContentQuery query, CancellationToken ct)
    {
        if (query.Root is null) return Result<ContentReport>.Invalid(new ValidationError("root", Texts.T("Send the content tree's root node.")));

        var resolve = await PublishedFields.ForTreeAsync(fields, query.Root, ct);
        var issues = ContentRules.Validate(validator, query.Root, resolve, tenant.TenantId).ToList();
        // The owners and the withdrawn files are asked about what the values' rules leave: not about hidden values.
        var shown = ContentRules.Apply(query.Root, resolve);
        var nodes = LookupReferences.Nodes(shown, resolve).ToList();
        ContentRules.CheckFiles(nodes, query.Files, issues);
        await LookupReferences.CheckAsync(nodes, lookups, issues, ct);
        await UserReferences.CheckAsync(nodes, users, issues, ct);
        EmbedReferences.Check(nodes, embeds?.Current ?? EmbedRules.Defaults, issues);
        var withdrawn = WithdrawnAssets.Find(shown, resolve);
        if (query.Publish) issues.AddRange(withdrawn);
        return ContentReport.Of(issues, query.Publish ? null : withdrawn);
    }
}
