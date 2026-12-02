using System.Reflection;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.DynamicFields.Core.DisplayAggregate;
using soft.square.net.WebApi.Modules.DynamicFields.Core.FieldAggregate;

namespace soft.square.net.WebApi.Modules.DynamicFields.Infrastructure.Data;

/// <summary>
/// The module's tenant data: schema "dynamicfields" in each tenant's database (table prefix on engines without schemas).
/// The platform's <see cref="TenantDbContext"/> adds the tenant filter on every <c>ITenantOwned</c> entity, stamps the
/// tenant on save and dispatches domain events. The entity mappings are the <c>IEntityTypeConfiguration</c> classes in
/// <c>Data/Config</c>; the migrations, one set per engine, are in <c>Data/Migrations/&lt;Provider&gt;</c>.
/// </summary>
public sealed class DynamicFieldsDbContext(DbContextOptions<DynamicFieldsDbContext> options, ITenantContext tenant) : TenantDbContext(options, tenant)
{
    protected override string Schema => "dynamicfields";

    /// <summary>The outbox (and inbox) tables, for <c>dynamicfields.display-published.v1</c>.</summary>
    protected override bool UsesIntegrationEvents => true;

    public DbSet<FieldDefinition> Fields => Set<FieldDefinition>();
    public DbSet<FieldDisplay> Displays => Set<FieldDisplay>();

    protected override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

        if (Database.ProviderName == "Oracle.EntityFrameworkCore")
        {
            // Oracle maps an unbounded string to NVARCHAR2(2000); a field with many properties is larger.
            modelBuilder.Entity<FieldDefinition>().Property(f => f.DraftJson).HasColumnType("NCLOB");
            modelBuilder.Entity<FieldVersion>().Property(v => v.SnapshotJson).HasColumnType("NCLOB");
            modelBuilder.Entity<FieldDisplay>().Property(d => d.DraftJson).HasColumnType("NCLOB");
            modelBuilder.Entity<DisplayRevision>().Property(r => r.SnapshotJson).HasColumnType("NCLOB");
        }
    }
}
