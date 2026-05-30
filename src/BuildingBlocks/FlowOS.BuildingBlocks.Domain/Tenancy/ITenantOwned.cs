namespace FlowOS.BuildingBlocks.Domain.Tenancy;

public interface ITenantOwned
{
    TenantId TenantId { get; }
}
