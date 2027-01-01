using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.Core;
using soft.square.net.WebApi.Contracts.Lookups;
using soft.square.net.WebApi.Contracts.Security;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Embeds;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;

/// <summary>
/// Check a post's content tree as <c>POST /content/validate</c> does, when the caller sends only what changed (proposal
/// #24): a subtree it has not changed since the last check may be a stub, its <see cref="ContentHash"/> only.
/// <list type="bullet">
/// <item>Stubs are restored from <see cref="CheckedSubtrees"/>; any that is not there makes the answer list it in
/// <see cref="PartialContentReport.Missing"/>, and nothing is checked.</item>
/// <item>The tree rules (root, allowed children and their versions, counts, node ids, the node and depth limits) run
/// over the whole tree, with the engine the module uses. Each node's own values (content and style) are checked once
/// per hash, engine and language: a node already checked reuses its issues, the others are checked and kept.</item>
/// <item>The checks after the engine (the values' rules about files, lookups, users, embeds, withdrawn files) run over the whole tree as
/// they do for a full check: they ask the owners, whose answers change over time.</item>
/// </list>
/// So the answer has the same issues and warnings as a full check of the same tree; only their order may differ.
/// </summary>
public sealed record ValidatePartialQuery(PartialNode Root, bool Publish = false,
    IReadOnlyDictionary<string, ContentFile>? Files = null) : IQuery<Result<PartialContentReport>>;

public sealed class ValidatePartialHandler(
    IReadRepository<FieldDefinition> fields, ILookupClient lookups, IUserNames users, IContentValidator validator, ITenantContext tenant,
    CheckedSubtrees store, IOptions<DynamicFieldsOptions> options, EmbedPolicy? embeds = null)
    : IQueryHandler<ValidatePartialQuery, Result<PartialContentReport>>
{
    /// <summary>
    /// What each node's content is replaced with in the tree rules' pass: not an object, so every engine reports
    /// <see cref="IssueCodes.ContentNotObject"/> exactly where it reaches a node's values, and checks nothing else in them.
    /// </summary>
    private static readonly JsonElement Skipped = JsonDocument.Parse("\"skipped\"").RootElement.Clone();

    public async ValueTask<Result<PartialContentReport>> Handle(ValidatePartialQuery query, CancellationToken ct)
    {
        if (query.Root is null) return Result<PartialContentReport>.Invalid(new ValidationError("root", Texts.T("Send the content tree's root node.")));
        var tenantId = tenant.TenantId ?? "";

        var missing = new List<string>();
        var root = Restore(query.Root, "", tenantId, missing);
        if (missing.Count > 0 || root is null) return new PartialContentReport(false, [], [], missing, null);

        // Every node with its path and hash; the tree rules' pass sees the same tree with the values left out.
        var nodes = new List<(string At, ContentNode Node, string Hash)>();
        var rootHash = ContentHash.Walk(root, "", (at, node, hash) => nodes.Add((at, node, hash)));
        var byPath = nodes.ToDictionary(n => n.At, StringComparer.Ordinal);
        var resolve = await PublishedFields.ForTreeAsync(fields, root, ct);

        var issues = new List<ContentIssue>();
        var reached = new HashSet<string>(StringComparer.Ordinal);
        foreach (var issue in validator.Validate(Skeleton(root), resolve, tenantId))
        {
            var (at, rest) = Split(issue.Path);
            if (!byPath.ContainsKey(at) || !(IsUnder(rest, "/content") || IsUnder(rest, "/style")))
            {
                issues.Add(issue);
                continue;
            }
            if (rest == "/content" && issue.Code == IssueCodes.ContentNotObject.Code) reached.Add(at);
        }

        // Each node's own values, where the walk reached them, from the store or checked now. Kept either way.
        var key = $"{options.Value.ValidationEngine}|{CultureInfo.CurrentUICulture.Name}|{CultureInfo.CurrentCulture.Name}";
        foreach (var (at, node, hash) in nodes)
        {
            var entry = store.Keep(tenantId, hash, node);
            if (!reached.Contains(at) || resolve(node.Field ?? "", node.FieldVersion) is not { } field) continue;
            var values = entry.Values.GetOrAdd(key, _ => ContentRules.ValidateValues(validator, field, node.Content, node.Style, tenantId));
            issues.AddRange(values.Select(i => i with { Path = at + i.Path }));
        }

        // As a full check does: the owners are asked about the whole tree, as the values' rules leave it.
        var shown = ContentRules.Apply(root, resolve);
        var references = LookupReferences.Nodes(shown, resolve).ToList();
        // Not kept per hash: the files behind an unchanged node's ids may have changed.
        ContentRules.CheckFiles(references, query.Files, issues);
        await LookupReferences.CheckAsync(references, lookups, issues, ct);
        await UserReferences.CheckAsync(references, users, issues, ct);
        EmbedReferences.Check(references, embeds?.Current ?? EmbedRules.Defaults, issues);
        var withdrawn = WithdrawnAssets.Find(shown, resolve);
        if (query.Publish) issues.AddRange(withdrawn);
        return new PartialContentReport(issues.Count == 0, issues, query.Publish ? [] : withdrawn, [], rootHash);
    }

    /// <summary>The tree the request names: stubs restored from the store, the rest with values that outlive the request.</summary>
    private ContentNode? Restore(PartialNode? node, string at, string tenantId, List<string> missing)
    {
        if (node is null) return null;
        if (node.Hash is { } hash)
        {
            var entry = store.Find(tenantId, hash);
            if (entry is null) missing.Add(at);
            return entry?.Node;
        }
        List<ContentNode>? children = null;
        if (node.Children is { } sent)
        {
            children = new List<ContentNode>(sent.Count);
            for (var i = 0; i < sent.Count; i++) children.Add(Restore(sent[i], $"{at}/children/{i}", tenantId, missing)!);
        }
        return new ContentNode(node.Field!, node.FieldVersion ?? 0, Keep(node.Content), Keep(node.Style), children, node.NodeId);
    }

    /// <summary>A value that outlives the request; null (sent as null or not at all) is no value, as the checks read it.</summary>
    private static JsonElement Keep(JsonElement? value) => value is { ValueKind: not (JsonValueKind.Undefined or JsonValueKind.Null) } v ? v.Clone() : default;

    /// <summary>The same tree, each node's content <see cref="Skipped"/> and its style absent.</summary>
    private static ContentNode Skeleton(ContentNode node) =>
        new(node.Field, node.FieldVersion, Skipped, default,
            node.Children is null ? null : [.. node.Children.Select(c => c is null ? null! : Skeleton(c))], node.NodeId);

    /// <summary>A JSON Pointer split after its node's path (<c>/children/2/children/0</c>) and the rest.</summary>
    public static (string Node, string After) Split(string path)
    {
        const string step = "/children/";
        var end = 0;
        while (string.CompareOrdinal(path, end, step, 0, step.Length) == 0)
        {
            var digits = end + step.Length;
            var stop = digits;
            while (stop < path.Length && char.IsAsciiDigit(path[stop])) stop++;
            if (stop == digits || (stop < path.Length && path[stop] != '/')) break;
            end = stop;
        }
        return (path[..end], path[end..]);
    }

    private static bool IsUnder(string rest, string part) =>
        rest == part || (rest.StartsWith(part, StringComparison.Ordinal) && rest.Length > part.Length && rest[part.Length] == '/');
}
