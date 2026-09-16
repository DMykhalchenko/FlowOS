// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.Queries;

public sealed record GetTenantIntegrationAdminStatusQuery(TenantId TenantId, DateTimeOffset ViewedAt);

public sealed class TenantIntegrationAdminStatusQueryHandler
{
    private readonly ITenantIntegrationRepository _integrations;
    private readonly IProviderCapabilityRegistry _capabilityRegistry;
    private readonly IIntegrationEventLogger _eventLogger;

    public TenantIntegrationAdminStatusQueryHandler(
        ITenantIntegrationRepository integrations,
        IProviderCapabilityRegistry capabilityRegistry,
        IIntegrationEventLogger eventLogger)
    {
        _integrations = integrations;
        _capabilityRegistry = capabilityRegistry;
        _eventLogger = eventLogger;
    }

    public async Task<TenantIntegrationAdminStatus> HandleAsync(
        GetTenantIntegrationAdminStatusQuery query,
        CancellationToken cancellationToken)
    {
        var configured = await _integrations.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var configuredByCapability = configured.ToDictionary(i => (i.Provider, i.Capability));
        var items = new List<TenantIntegrationAdminItem>();

        foreach (var provider in Enum.GetValues<ExternalProvider>())
        {
            foreach (var capability in Enum.GetValues<ExternalCapability>())
            {
                if (!IntegrationErrors.IsCapabilityAllowed(provider, capability))
                {
                    continue;
                }

                configuredByCapability.TryGetValue((provider, capability), out var integration);
                items.Add(ToAdminItem(provider, capability, integration));
            }
        }

        foreach (var integration in configured)
        {
            await _eventLogger.LogAsync(
                query.TenantId,
                integration.Provider,
                integration.Capability,
                IntegrationEventTypes.TenantIntegrationViewed,
                idempotencyKey: null,
                errorCode: null,
                detail: null,
                query.ViewedAt,
                cancellationToken).ConfigureAwait(false);
        }

        return new TenantIntegrationAdminStatus(
            query.TenantId,
            items
                .OrderBy(i => i.Provider, StringComparer.Ordinal)
                .ThenBy(i => i.Capability, StringComparer.Ordinal)
                .ToArray());
    }

    private TenantIntegrationAdminItem ToAdminItem(
        ExternalProvider provider,
        ExternalCapability capability,
        TenantIntegration? integration)
    {
        var isCapabilityEnabled = _capabilityRegistry.IsCapabilityEnabled(provider, capability);
        var status = integration?.Status.ToString() ?? IntegrationStatus.Inactive.ToString();
        var canRevoke = integration is not null && integration.IsEnabled;

        return new TenantIntegrationAdminItem(
            provider.ToString(),
            capability.ToString(),
            status,
            integration?.LastSyncAt,
            integration?.LastError,
            isCapabilityEnabled,
            integration is not null,
            canRevoke,
            isCapabilityEnabled && !canRevoke);
    }
}
