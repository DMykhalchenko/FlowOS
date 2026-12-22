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
