using System.Globalization;
using Microsoft.Extensions.Logging;

namespace soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

/// <summary>
/// The startup line about <see cref="DynamicFieldsOptions.ValidationEngine"/>, logged once per module load: a warning
/// while a host is on <see cref="ValidationEngine.Compare"/> (it stays there until someone sets schema on the Host
/// Modules page; nothing switches it), an information line on <see cref="ValidationEngine.Legacy"/>, nothing on the
/// schema engine.
/// </summary>
public static class EngineNotice
{
    /// <summary>The setting, as the Host Modules page shows it.</summary>
    public const string Setting = "DynamicFields:ValidationEngine";

    public static void Log(ILogger log, ValidationEngine engine, EngineDifferenceSummary differences)
    {
        switch (engine)
        {
            case ValidationEngine.Compare:
                log.LogWarning(
                    "DynamicFields checks content with {Setting}=compare: the legacy rules answer and the schema engine runs beside them, " +
                    "logging where they differ ({Count} difference(s) in the last {Days} days, last {Last}; counted since {Since}). " +
                    "Switch to the schema engine on the Host Modules page: open the settings of dynamicfields and set {Setting}=schema, " +
                    "or use the button in DynamicFields' validation engine panel there. The legacy and compare engines will be removed " +
                    "once no host has logged a difference for {Days} days.",
                    Setting, differences.Count, differences.Days, Format(differences.Last), Format(differences.Since), Setting, differences.Days);
                break;
            case ValidationEngine.Legacy:
                log.LogInformation(
                    "DynamicFields checks content with the legacy rules ({Setting}=legacy, the way back). The schema engine is the default: " +
                    "set {Setting}=schema in the settings of dynamicfields on the Host Modules page to use it.",
                    Setting, Setting);
                break;
        }
    }

    private static string Format(DateTimeOffset? at) =>
        at?.UtcDateTime.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture) ?? "never";
}
