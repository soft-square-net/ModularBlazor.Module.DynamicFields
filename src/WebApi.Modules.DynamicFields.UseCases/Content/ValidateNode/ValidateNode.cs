using soft.square.net.WebApi.Modules.DynamicFields.Core;
using System.Text.Json;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate.Specifications;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidateNode;

/// <summary>
/// Check one node's values and style against a published field version, without its parent or children: what the
/// edit dialog asks before it closes. 404 when the version is not published.
/// </summary>
public sealed record ValidateNodeQuery(string Field, int FieldVersion, JsonElement Content, JsonElement Style,
    IReadOnlyDictionary<string, ContentFile>? Files = null) : IQuery<Result<ContentReport>>;

public sealed class ValidateNodeHandler(IReadRepository<FieldDefinition> fields, ILookupClient lookups, IUserNames users, IContentValidator validator, ITenantContext tenant, EmbedPolicy? embeds = null) : IQueryHandler<ValidateNodeQuery, Result<ContentReport>>
{
    public async ValueTask<Result<ContentReport>> Handle(ValidateNodeQuery query, CancellationToken ct)
    {
        var field = await fields.FirstOrDefaultAsync(new FieldDetailSpec(query.Field ?? ""), ct);
        if (field?.GetVersion(query.FieldVersion) is not { } version)
            return Result<ContentReport>.NotFound(Texts.T("Field '{0}' version {1} is not published.", query.Field, query.FieldVersion));

        var issues = ContentRules.ValidateValues(validator, version.Snapshot, query.Content, query.Style, tenant.TenantId).ToList();
        var shown = ContentRules.Apply(version.Snapshot, query.Content);
        var node = new ContentNode(version.Snapshot.Key, version.Snapshot.Version, shown, query.Style);
        ContentRules.CheckFiles([(node, version.Snapshot, "")], query.Files, issues);
        await LookupReferences.CheckAsync([(node, version.Snapshot, "")], lookups, issues, ct);
        await UserReferences.CheckAsync([(node, version.Snapshot, "")], users, issues, ct);
        EmbedReferences.Check([(node, version.Snapshot, "")], embeds?.Current ?? EmbedRules.Defaults, issues);
        // MD3: a withdrawn file's placeholder is kept on save, with a warning to replace it before publishing.
        return ContentReport.Of(issues, WithdrawnAssets.Find(version.Snapshot, shown));
    }
}
