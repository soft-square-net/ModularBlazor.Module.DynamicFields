using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.DynamicFields.UseCases.Content.Engine;

namespace soft.square.net.WebApi.Modules.DynamicFields.Web.Configurations;

/// <summary>
/// Logs <see cref="EngineNotice"/> when the module starts (the runtime starts a module's hosted services on each load,
/// so after a settings change too), and writes the difference journal when it stops.
/// </summary>
public sealed class EngineStartupNotice(IOptions<DynamicFieldsOptions> options, EngineDifferenceJournal journal, ILoggerFactory loggers)
    : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        EngineNotice.Log(loggers.CreateLogger("soft.square.net.WebApi.Modules.DynamicFields"), options.Value.ValidationEngine, journal.Summary());
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        journal.Flush();
        return Task.CompletedTask;
    }
}
