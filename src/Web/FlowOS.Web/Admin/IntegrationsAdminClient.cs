// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Admin;

public interface IIntegrationsAdminClient
{
    // Every allowed provider×capability with its connection state, last sync, last error, and whether it
    // can be revoked (#1313). Cross-cutting read the raw-HTML /admin/integrations page also used, now
    // rendered by the Blazor settings tab.
    Task<IReadOnlyList<TenantIntegrationAdminItem>> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Disable (revoke) one provider capability. Returns false when the route names no configured, revocable
    // integration — the same contract the endpoint's POST revoke had.
    Task<bool> RevokeAsync(TenantId tenantId, string provider, string capability, CancellationToken cancellationToken);
}

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// a settings body and its siblings never share (and race on) the one circuit-scoped DbContext — the #2453
// hazard. See ADR-0014, the same shape as StudioSettingsClient.
public sealed class IntegrationsAdminClient : IIntegrationsAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public IntegrationsAdminClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<IReadOnlyList<TenantIntegrationAdminItem>> GetStatusAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // #3173 — a live probe before the read, not a background job: an admin-settings-tab load is a
        // cheap, infrequent cadence for one Calendar API call per connected tenant. Never lets a probe
        // failure hide the read itself (ProbeGoogleIntegrationHealthHandler never throws), so a probe
        // outage degrades to "as recorded", not to the whole tab failing to load.
        var probe = scope.ServiceProvider.GetRequiredService<ProbeGoogleIntegrationHealthHandler>();
        await probe.HandleAsync(new ProbeGoogleIntegrationHealthQuery(tenantId), cancellationToken).ConfigureAwait(false);

        var handler = scope.ServiceProvider.GetRequiredService<TenantIntegrationAdminStatusQueryHandler>();
        var status = await handler
            .HandleAsync(new GetTenantIntegrationAdminStatusQuery(tenantId, DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);
        return status.Integrations;
    }

    public async Task<bool> RevokeAsync(TenantId tenantId, string provider, string capability, CancellationToken cancellationToken)
    {
        // The status items carry Provider/Capability as their enum names, so parsing back is total for any
        // value the query produced; an unparseable pair is treated as "nothing to revoke", not an error.
        if (!Enum.TryParse<ExternalProvider>(provider, ignoreCase: true, out var parsedProvider)
            || !Enum.TryParse<ExternalCapability>(capability, ignoreCase: true, out var parsedCapability))
            return false;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<DisableTenantIntegrationHandler>();
        return await handler
            .HandleAsync(new DisableTenantIntegrationCommand(tenantId, parsedProvider, parsedCapability, DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);
    }
}
