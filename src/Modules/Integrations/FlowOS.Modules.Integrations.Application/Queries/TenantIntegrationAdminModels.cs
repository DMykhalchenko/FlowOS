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
    bool CanRevoke);

public sealed record TenantIntegrationAdminStatus(
    TenantId TenantId,
    IReadOnlyList<TenantIntegrationAdminItem> Integrations);
