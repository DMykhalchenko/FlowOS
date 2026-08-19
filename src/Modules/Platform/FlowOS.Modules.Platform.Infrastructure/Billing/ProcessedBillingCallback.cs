// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The idempotency ledger row for one reconciled platform-billing webhook (#3180d). Infrastructure-owned
// bookkeeping, not a domain aggregate — the same shape as AdminAuditLog in this module: a persisted record
// with no invariants or events. Uniqueness on (OrderId, Status) is the hard backstop that makes a replayed
// callback a no-op even under a concurrent race (the reconcile commits it in the same transaction as the
// transition it guards).
public sealed class ProcessedBillingCallback
{
    public Guid Id { get; private set; }
    public string OrderId { get; private set; } = string.Empty;
    public string Status { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAt { get; private set; }

    // Required by EF Core for materialization.
    private ProcessedBillingCallback() { }

    public ProcessedBillingCallback(string orderId, string status, DateTimeOffset processedAt)
    {
        Id = Guid.NewGuid();
        OrderId = orderId;
        Status = status;
        ProcessedAt = processedAt;
    }
}
