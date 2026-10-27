// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

// DEC-296 K-T2 — the only read that carries a suspension's cause to the owner. It returns the closed
// display value, never Tenant.Suspend's operator text, so a caller cannot surface that text by accident.
public interface ITenantSuspensionReasonQuery
{
    Task<SuspensionDisplayReason> GetDisplayReasonAsync(TenantId tenantId, CancellationToken cancellationToken);
}
