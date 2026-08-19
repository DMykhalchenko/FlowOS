// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Audit;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

// #3250 — one persisted trial-policy-change audit row. Infrastructure-owned bookkeeping, not a domain
// aggregate (no invariants, no events) — the same shape as ProcessedBillingCallback / AdminAuditLog.
// SourceOutboxMessageId is unique: a replayed outbox event (delivery is at-least-once) maps to the same
// id and is refused by the unique index, the database backstop behind the writer's check-then-insert.
public sealed class TrialPolicyChangeAudit
{
    public Guid Id { get; private set; }
    public Guid SourceOutboxMessageId { get; private set; }
    public TenantId TenantId { get; private set; }
    public bool Enabled { get; private set; }
    public TrialPricingMode Mode { get; private set; }
    public long? DiscountedPriceKopecks { get; private set; }
    public bool? PreviousEnabled { get; private set; }
    public TrialPricingMode? PreviousMode { get; private set; }
    public long? PreviousDiscountedPriceKopecks { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    // Required by EF Core for materialization.
    private TrialPolicyChangeAudit() { }

    public static TrialPolicyChangeAudit From(TrialPolicyChangeAuditEntry entry) =>
        new()
        {
            Id = Guid.NewGuid(),
            SourceOutboxMessageId = entry.SourceOutboxMessageId,
            TenantId = entry.TenantId,
            Enabled = entry.Enabled,
            Mode = entry.Mode,
            DiscountedPriceKopecks = entry.DiscountedPriceKopecks,
            PreviousEnabled = entry.PreviousEnabled,
            PreviousMode = entry.PreviousMode,
            PreviousDiscountedPriceKopecks = entry.PreviousDiscountedPriceKopecks,
            OccurredAt = entry.OccurredAt,
        };
}
