using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.DynamicFields.UnitTests;

/// <summary>The request's tenant, as the platform resolves it (null: no tenant).</summary>
public sealed class TestTenant(string? id) : ITenantContext
{
    public TenantInfo? Tenant { get; } = id is null ? null : new TenantInfo(id, id, TenantStatus.Active, [], "", "");
    public string? ResolvedBy => "test";
}
