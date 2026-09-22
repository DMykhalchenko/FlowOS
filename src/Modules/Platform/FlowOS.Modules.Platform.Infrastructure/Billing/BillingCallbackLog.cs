// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// The idempotency ledger over the shared PlatformDbContext (#3180d). Record only STAGES the row — it does
// not save; the reconcile handler's single SaveChanges commits it atomically with the transition it guards,
// so a crash between "transition applied" and "dedup written" is impossible.
public sealed class BillingCallbackLog : IBillingCallbackLog
{
    private readonly PlatformDbContext _db;

    public BillingCallbackLog(PlatformDbContext db) => _db = db;

    public Task<bool> IsProcessedAsync(string orderId, string status, CancellationToken cancellationToken)
        => _db.ProcessedBillingCallbacks.AnyAsync(
            c => c.OrderId == orderId && c.Status == status, cancellationToken);

    public Task RecordAsync(string orderId, string status, DateTimeOffset processedAt, CancellationToken cancellationToken)
    {
        _db.ProcessedBillingCallbacks.Add(new ProcessedBillingCallback(orderId, status, processedAt));
        return Task.CompletedTask;
    }

    public async Task<BillingCallbackRecord?> FindLatestByOrderIdAsync(string orderId, CancellationToken cancellationToken)
    {
        var row = await _db.ProcessedBillingCallbacks
            .Where(c => c.OrderId == orderId)
            .OrderByDescending(c => c.ProcessedAt)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return row is null ? null : new BillingCallbackRecord(row.Status, row.ProcessedAt);
    }
}
