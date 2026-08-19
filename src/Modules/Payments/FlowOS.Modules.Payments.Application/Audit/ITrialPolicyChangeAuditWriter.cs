// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Audit;

// #3250 — the durable audit sink for trial-policy changes. There was no domain-level audit sink before
// this (the CLI's .flowos-tooling/audit.json is a different thing), so this task defines the first one,
// in the module that owns the policy — mirroring how Payments already owns its own bookkeeping records
// rather than pushing them into another module. The outbox consumer (Web) records through this port; the
// infrastructure decides where the row lands.
//
// RecordAsync MUST be idempotent: outbox delivery is at-least-once, so the same change can arrive twice.
// SourceOutboxMessageId (stable across replays) is the dedup key.
public interface ITrialPolicyChangeAuditWriter
{
    Task RecordAsync(TrialPolicyChangeAuditEntry entry, CancellationToken cancellationToken);
}

// A trial-policy change, as the audit records it: the new state, the state it replaced (Previous* null on
// first creation), when it happened, and the outbox message it came from (the idempotency key).
public sealed record TrialPolicyChangeAuditEntry(
    Guid SourceOutboxMessageId,
    TenantId TenantId,
    bool Enabled,
    TrialPricingMode Mode,
    long? DiscountedPriceKopecks,
    bool? PreviousEnabled,
    TrialPricingMode? PreviousMode,
    long? PreviousDiscountedPriceKopecks,
    DateTimeOffset OccurredAt);
