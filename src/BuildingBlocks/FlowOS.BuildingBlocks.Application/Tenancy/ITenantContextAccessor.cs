namespace FlowOS.BuildingBlocks.Application.Tenancy;

public interface ITenantContextAccessor
{
    ITenantContext Current { get; }

    IDisposable BeginScope(TenantScope scope);
}
