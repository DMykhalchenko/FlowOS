// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Integrations.Application.Queries;

public sealed record TenantIntegrationAdminItem(
    string Provider,
    string Capability,
    string ConnectionStatus,
    DateTimeOffset? LastSyncAt,
    string? LastError,
    bool IsCapabilityEnabled,
    bool IsConfigured,
    bool CanRevoke,
    // #3173 — the capability is enabled and there is nothing to revoke yet (no integration row, or one
    // that is Pending/Inactive/Error). Provider-agnostic domain truth; whether the UI actually HAS a
    // connect endpoint for this provider/capability pair is a separate, UI-layer question — this field
    // only says a connect action would be meaningful, not that one exists.
    bool CanConnect);

public sealed record TenantIntegrationAdminStatus(
    TenantId TenantId,
    IReadOnlyList<TenantIntegrationAdminItem> Integrations);
