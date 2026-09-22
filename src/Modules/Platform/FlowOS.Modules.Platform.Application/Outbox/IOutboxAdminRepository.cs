// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Outbox;

// #5987 — an Application-owned port onto the outbox log. Never exposes OutboxMessage or
// IOutboxEventHandler by name: those live in FlowOS.BuildingBlocks.Infrastructure, which
// Platform.Application may not reference (tests/Architecture → M1ModuleApplication_DoesNotReference
// Infrastructure). The implementation (Platform.Infrastructure) does all the real OutboxMessage work.
public interface IOutboxAdminRepository
{
    Task<IReadOnlyList<StuckOutboxMessageView>> ListStuckAsync(CancellationToken cancellationToken);

    /// <summary>Stages the requeue on the tracked context WITHOUT saving — the caller's own
    /// <see cref="SaveChangesAsync"/> commits it in the same transaction as the audit entry.</summary>
    Task<OutboxRequeueOutcome> TryStageRequeueAsync(Guid messageId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
