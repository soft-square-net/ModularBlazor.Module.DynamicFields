using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Module.DynamicFields.Admin;

// The validation engine hint beside the host's Host Modules page (/host-modules): a context panel, the platform's way
// for a module to add to another page. Platform operators only (the Host Modules API's permission); its tab carries a
// "compare" warning badge while the host runs the compare engine (GET /api/dynamicfields/engine/badge).
[assembly: ContextPanel(EngineHintKeys.PanelId, "Validation engine", typeof(EngineHint), ForRoutes = new[] { EngineHintKeys.Route },
    Permissions = new[] { EngineHintKeys.Permission }, Badge = "api/dynamicfields/engine/badge", Icon = "shield-check", Order = 50)]

namespace soft.square.net.Module.DynamicFields.Admin;

/// <summary>Where the validation engine hint shows, and for whom.</summary>
public static class EngineHintKeys
{
    /// <summary>The panel's local id; its contribution id is "Module.DynamicFields:validation-engine".</summary>
    public const string PanelId = "validation-engine";

    /// <summary>The host's Host Modules page (base-relative).</summary>
    public const string Route = "host-modules";

    /// <summary>The platform permission of the host's module admin API (PlatformPermissions.ModulesManage).</summary>
    public const string Permission = "platform.modules.manage";
}
