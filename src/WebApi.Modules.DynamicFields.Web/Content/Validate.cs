using System.Text.Json;
using soft.square.net.WebApi.Modules.DynamicFields.Core.ContentValidation;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Validate;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidateNode;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.ValidatePartial;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Content;

/// <summary>
/// POST /content/validate: check a post's content tree against the published fields it names. 200 with
/// <c>{ valid, issues, warnings }</c> either way; nothing is stored. <c>?publish=true</c>: checked as before a publish,
/// so a withdrawn file's placeholder (MD3) is an issue, not a warning.
/// </summary>
public sealed class Validate : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder content) =>
        content.MapPost("/validate", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ValidateContent")
            .WithSummary("Check a content tree against its published fields; every problem comes back with a JSON Pointer. publish=true: as before a publish (a withdrawn file must be replaced).");

    private static async Task<Results<Ok<ContentReport>, ProblemHttpResult>> HandleAsync(ContentTree tree, ISender sender, CancellationToken ct,
        bool publish = false) =>
        (await sender.Send(new ValidateContentQuery(tree.Root, publish, tree.Files), ct)).ToOkResult();
}

/// <summary>
/// POST /content/validate-node: check one node's content and style against its field version, without its place in a
/// tree. 200 with <c>{ valid, issues }</c>; 404 when the version is not published.
/// </summary>
public sealed class ValidateNode : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder content) =>
        content.MapPost("/validate-node", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ValidateNode")
            .WithSummary("Check one node's content and style against its field version (what the edit dialog checks).");

    private static async Task<Results<Ok<ContentReport>, ProblemHttpResult>> HandleAsync(NodeValues node, ISender sender, CancellationToken ct) =>
        (await sender.Send(new ValidateNodeQuery(node.Field, node.FieldVersion, node.Content, node.Style, node.Files), ct)).ToOkResult();
}

/// <summary>
/// POST /content/validate-partial: what /content/validate answers, when the caller sends only what changed. Any subtree
/// may be a stub, <c>{ hash }</c> (its <see cref="ContentHash"/>), for one DynamicFields has checked before; the tree rules
/// run over the whole tree, a node's values are checked once per hash. 200 with <c>{ valid, issues, warnings, missing,
/// hash }</c>: <c>missing</c> lists the stubs no longer known (nothing was checked; send them in full), <c>hash</c> is the
/// root's. <c>?publish=true</c> as for /content/validate. See docs/partial-validate.md.
/// </summary>
public sealed class ValidatePartial : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder content) =>
        content.MapPost("/validate-partial", HandleAsync)
            .RequirePermission(DynamicFieldsPermissions.Read)
            .WithName("DynamicFields_ValidateContentPartial")
            .WithSummary("Check a content tree whose unchanged subtrees are sent as their content hash only; the same issues as /content/validate. missing: stubs to send in full again.");

    private static async Task<Results<Ok<PartialContentReport>, ProblemHttpResult>> HandleAsync(PartialTree tree, ISender sender, CancellationToken ct,
        bool publish = false) =>
        (await sender.Send(new ValidatePartialQuery(tree.Root, publish, tree.Files), ct)).ToOkResult();
}
