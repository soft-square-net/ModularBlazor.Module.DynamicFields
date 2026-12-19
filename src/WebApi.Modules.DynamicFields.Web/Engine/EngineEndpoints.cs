using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Engine;

/// <summary>
/// The validation engine this host runs and how often compare's two engines disagreed: for the Host Modules hint, so
/// platform operators only (<see cref="PlatformPermissions.ModulesManage"/>, the permission of the Host Modules API).
/// </summary>
/// <param name="Engine">legacy, schema or compare: the effective <c>DynamicFields:ValidationEngine</c>.</param>
/// <param name="Differences">Disagreements (and schema engine failures) in the last <paramref name="Days"/> days.</param>
/// <param name="Days">The window, today included.</param>
/// <param name="LastDifference">The last one ever counted on this host; null: none.</param>
/// <param name="CountingSince">When this host started counting.</param>
public sealed record EngineStatusDto(string Engine, int Differences, int Days, DateTimeOffset? LastDifference, DateTimeOffset CountingSince);

/// <summary>A badge for the hint's tab (the platform's menu badge object): "compare" while the host is on compare.</summary>
public sealed record EngineBadgeDto(int Count, string? Text, string? Tone, string? Label);

/// <summary>GET /engine: the validation engine and compare's differences.</summary>
public sealed class GetEngineStatus : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder engine) =>
        engine.MapGet("/", Handle)
            .RequirePermission(PlatformPermissions.ModulesManage)
            .WithName("DynamicFields_GetEngineStatus")
            .WithSummary("The validation engine this host runs (DynamicFields:ValidationEngine) and how many differences the compare engine logged in the last 30 days, with the last one.");

    public static EngineStatusDto Status(DynamicFieldsOptions options, EngineDifferenceJournal journal)
    {
        var summary = journal.Summary();
        return new EngineStatusDto(options.ValidationEngine.ToString().ToLowerInvariant(), summary.Count, summary.Days, summary.Last, summary.Since);
    }

    private static Ok<EngineStatusDto> Handle(IOptions<DynamicFieldsOptions> options, EngineDifferenceJournal journal) =>
        TypedResults.Ok(Status(options.Value, journal));
}

/// <summary>GET /engine/badge: the hint tab's badge ("compare", a warning) while the host is on compare; otherwise none.</summary>
public sealed class GetEngineBadge : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder engine) =>
        engine.MapGet("/badge", Handle)
            .RequirePermission(PlatformPermissions.ModulesManage)
            .WithName("DynamicFields_GetEngineBadge")
            .WithSummary("The badge of the Host Modules validation engine panel: 'compare' (a warning) while the host is on compare, otherwise count 0 (no badge).");

    public static EngineBadgeDto Badge(ValidationEngine engine) => engine == ValidationEngine.Compare
        ? new EngineBadgeDto(0, "compare", "warning", "DynamicFields runs the compare engine: switch to schema")
        : new EngineBadgeDto(0, null, null, null);

    private static Ok<EngineBadgeDto> Handle(IOptions<DynamicFieldsOptions> options) => TypedResults.Ok(Badge(options.Value.ValidationEngine));
}
