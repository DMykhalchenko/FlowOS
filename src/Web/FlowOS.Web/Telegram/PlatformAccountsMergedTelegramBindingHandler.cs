// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Modules.Telegram.Application.Commands;

namespace FlowOS.Web.Telegram;

// #6113 — the outbox consumer that closes the deviation flagged in review of PR #6105: this transfer used
// to run synchronously, inline, in UsersAdminClient.MergeAsync (the one sibling module of #6090-6095 that
// skipped its own outbox step because Web could already call Telegram directly). A transient failure there
// happened AFTER MergeAccountsHandler's Platform-local step had already committed (irreversible, DEC-137
// §2), and the caller reported it as an undifferentiated merge failure. This handler runs after that
// commit, on the drainer's own retry schedule, and never blocks or fails the merge request itself.
//
// Idempotent by construction, not by a dedup table: TransferPlatformTelegramBindingOnMergeHandler reads
// the retired account's ACTIVE bindings fresh on every call (ListActiveByActorAsync) and revokes them
// before adding the survivor's — so a redelivery of the same PlatformAccountsMerged (at-least-once,
// #2544/ADR-0015) finds zero active bindings left to move on its second run and no-ops, exactly the same
// idempotency shape DEC-137 §6 requires of every sibling consumer.
public sealed class PlatformAccountsMergedTelegramBindingHandler : IOutboxEventHandler
{
    private readonly TransferPlatformTelegramBindingOnMergeHandler _handler;

    public PlatformAccountsMergedTelegramBindingHandler(TransferPlatformTelegramBindingOnMergeHandler handler) =>
        _handler = handler;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PlatformAccountsMergedPayload>(message.Payload);
        if (payload is null)
            throw new InvalidOperationException(
                $"Outbox message {message.Id} carries an unreadable PlatformAccountsMerged payload.");

        await _handler.HandleAsync(
            new TransferPlatformTelegramBindingOnMergeCommand(payload.SurvivorAccountId, payload.RetiredAccountId),
            cancellationToken).ConfigureAwait(false);
    }

    // SurvivorAccountId/RetiredAccountId/MergeId are plain Guid on the event (not value objects), so they
    // serialize as bare JSON strings — unlike OperatorId (a PlatformActorId), which this consumer has no
    // use for and deliberately does not declare.
    private sealed record PlatformAccountsMergedPayload(
        Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, DateTimeOffset OccurredAtUtc);
}
