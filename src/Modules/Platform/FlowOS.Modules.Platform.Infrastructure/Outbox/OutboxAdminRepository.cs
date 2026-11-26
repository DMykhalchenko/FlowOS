// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Outbox;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Outbox;

// #5987 — reads/mutates OutboxMessage through the SAME scoped PlatformDbContext every other Platform
// repository uses (PlatformDbContext maps it via builder.AddOutbox(ownsMigration: true)), so a requeue
// and its audit entry commit in ONE transaction (ADR-0022), without a second DbContext.
public sealed class OutboxAdminRepository : IOutboxAdminRepository
{
    private readonly PlatformDbContext _db;
    private readonly OutboxRequeueSafetyRegistry _safety;

    public OutboxAdminRepository(PlatformDbContext db, OutboxRequeueSafetyRegistry safety)
    {
        _db = db;
        _safety = safety;
    }

    public async Task<IReadOnlyList<StuckOutboxMessageView>> ListStuckAsync(CancellationToken cancellationToken)
    {
        var messages = await _db.Set<OutboxMessage>()
            .AsNoTracking()
            .Where(m => m.HandledAtUtc == null && m.Attempts >= OutboxDrainer.MaxAttempts)
            .OrderBy(m => m.EventType).ThenByDescending(m => m.Attempts)
            .ThenBy(m => m.OccurredAtUtc).ThenBy(m => m.Id) // #11449 — every stuck row is at the maximum attempts, so Attempts alone ties them all
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return messages
            .Select(m => new StuckOutboxMessageView(
                m.Id,
                m.EventType,
                m.Attempts,
                OutboxDrainer.MaxAttempts,
                m.OccurredAtUtc,
                m.LastError ?? string.Empty,
                m.TenantId?.Value,
                OutboxPayloadIdentity.TryExtractSubjectId(m.Payload),
                _safety.SubscribersFor(m.EventType)))
            .ToList();
    }

    public async Task<OutboxRequeueOutcome> TryStageRequeueAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var message = await _db.Set<OutboxMessage>()
            .FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken)
            .ConfigureAwait(false);
        if (message is null)
            return OutboxRequeueOutcome.NotFound;

        if (message.HandledAtUtc is not null || message.Attempts < OutboxDrainer.MaxAttempts)
            return OutboxRequeueOutcome.NotStuck;

        if (!_safety.IsSafeToRequeue(message.EventType))
            return OutboxRequeueOutcome.UnsafeSubscriber;

        message.MarkRequeued();
        return OutboxRequeueOutcome.Staged;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
