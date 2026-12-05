using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core;

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure;

public static class InfrastructureServiceExtensions
{
    /// <summary>
    /// The module's data access, in the module's own container: the tenant DbContext, and through it
    /// <c>IRepository&lt;T&gt;</c> / <c>IReadRepository&lt;T&gt;</c> for every aggregate root (FieldDefinition) and the
    /// domain event dispatcher, and the integration outbox of that context (the module publishes
    /// <c>dynamicfields.display-published.v1</c> and subscribes to nothing). The connection comes from the tenant, so there
    /// is no connection string here.
    /// </summary>
    public static IServiceCollection AddInfrastructureServices(this IServiceCollection services)
    {
        services.AddTenantDbContext<DynamicFieldsDbContext>();
        services.AddIntegrationEvents<DynamicFieldsDbContext>(o => o.Source = "dynamicfields"); // the outbox
        services.AddScoped<IPackTransaction, PackTransaction>(); // a configuration pack's part, all or nothing
        return services;
    }
}
