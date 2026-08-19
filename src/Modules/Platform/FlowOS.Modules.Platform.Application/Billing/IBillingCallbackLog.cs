// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// The idempotency ledger for platform-billing webhooks (#3180d). A provider retries a callback until it
// gets a 200, so the same (order_id, status) can arrive many times — each replay must be a no-op, never a
// second Renew/Activate/dunning step. IsProcessed short-circuits the common replay; Record stages the
// dedup row on the SHARED PlatformDbContext so it commits ATOMICALLY with the transition it guards (the
// reconcile handler runs one SaveChanges). A concurrent replay that races past IsProcessed is caught by the
// unique (order_id, status) index — the whole transaction, transition included, rolls back rather than
// double-applying.
public interface IBillingCallbackLog
{
    Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken);

    Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken);
}
