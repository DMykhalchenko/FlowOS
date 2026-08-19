// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Infrastructure.Tenants;

public sealed class AdminAuditLog
{
    public Guid Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public string Actor { get; private set; } = string.Empty;
    public string Action { get; private set; } = string.Empty;
    public string? Reason { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    private AdminAuditLog() { }

    public static AdminAuditLog Record(TenantId tenantId, string actor, string action, string? reason, DateTimeOffset occurredAt)
        => new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Actor = actor,
            Action = action,
            Reason = reason,
            OccurredAt = occurredAt
        };
}
