namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases;

/// <summary>
/// The module's permissions, named <c>&lt;module&gt;.&lt;action&gt;</c>. Declare every permission the module uses (the
/// manifest lists <see cref="All"/>); activation fails on an undeclared one. Admins grant them per tenant.
/// </summary>
public static class DynamicFieldsPermissions
{
    public const string Read = "dynamicfields.read";
    public const string Manage = "dynamicfields.manage";
    public const string Displays = "dynamicfields.displays";

    /// <summary>
    /// Create a new display as a draft (the template library's "save the current look as a template"), never change an
    /// existing display or publish one. Default roles that may arrange posts get it in their seed; DynamicFields checks
    /// only its own permissions. <see cref="Displays"/> includes it.
    /// </summary>
    public const string DisplaysDraft = "dynamicfields.displays.draft";

    public static IReadOnlyList<PermissionDefinition> All { get; } =
    [
        new(Read, "Read fields and their published versions, and validate content against them."),
        new(Manage, "Create, change, publish and delete fields."),
        new(Displays, "Edit, publish and delete the displays that show fields' content (no review)."),
        new(DisplaysDraft, "Save a new display as a draft (a field template from the designer), without the right to change or publish displays.")
    ];
}
