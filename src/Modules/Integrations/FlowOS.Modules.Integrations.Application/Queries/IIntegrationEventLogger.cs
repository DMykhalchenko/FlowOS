using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Domain.Enums;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface IIntegrationEventLogger
{
    Task LogFailureAsync(TenantId tenantId, ExternalProvider provider, ExternalCapability capability, string errorCode, string detail, CancellationToken cancellationToken);
}
