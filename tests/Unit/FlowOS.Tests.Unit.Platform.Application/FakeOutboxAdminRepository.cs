// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Outbox;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5987 — the Application-owned port as a handler test sees it. SaveCount says whether the CALLER
// (rather than the repository itself) committed — RequeueOutboxMessageHandler must call it after
// staging the audit entry, in the same unit of work (ADR-0022).
internal sealed class FakeOutboxAdminRepository : IOutboxAdminRepository
{
    private readonly Dictionary<Guid, (int Attempts, DateTimeOffset? HandledAtUtc, bool WasRequeued)> _messages = [];
    private readonly HashSet<Guid> _unsafeMessages = [];

    public int SaveCount { get; private set; }

    public void Seed(Guid id, int attempts, DateTimeOffset? handledAtUtc, bool unsafeToRequeue = false)
    {
        _messages[id] = (attempts, handledAtUtc, false);
        if (unsafeToRequeue)
            _unsafeMessages.Add(id);
    }

    public bool WasRequeued(Guid id) => _messages.TryGetValue(id, out var m) && m.WasRequeued;

    public int AttemptsOf(Guid id) => _messages[id].Attempts;

    public DateTimeOffset? HandledAtUtcOf(Guid id) => _messages[id].HandledAtUtc;

    public Task<IReadOnlyList<StuckOutboxMessageView>> ListStuckAsync(CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<StuckOutboxMessageView>>(
            _messages
                .Where(kv => kv.Value.HandledAtUtc is null && kv.Value.Attempts >= 5)
                .Select(kv => new StuckOutboxMessageView(
                    kv.Key, "Some.Event", kv.Value.Attempts, 5, DateTimeOffset.UtcNow, "boom", null, null, []))
                .ToList());

    public Task<OutboxRequeueOutcome> TryStageRequeueAsync(Guid messageId, CancellationToken cancellationToken)
    {
        if (!_messages.TryGetValue(messageId, out var m))
            return Task.FromResult(OutboxRequeueOutcome.NotFound);

        if (m.HandledAtUtc is not null || m.Attempts < 5)
            return Task.FromResult(OutboxRequeueOutcome.NotStuck);

        if (_unsafeMessages.Contains(messageId))
            return Task.FromResult(OutboxRequeueOutcome.UnsafeSubscriber);

        _messages[messageId] = (0, null, true);
        return Task.FromResult(OutboxRequeueOutcome.Staged);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
