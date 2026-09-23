// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed class TransferPlatformTelegramBindingOnMergeHandler
{
    private readonly IPlatformTelegramBindingRepository _repository;

    public TransferPlatformTelegramBindingOnMergeHandler(IPlatformTelegramBindingRepository repository) =>
        _repository = repository;

    public async Task HandleAsync(TransferPlatformTelegramBindingOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var bindings = await _repository.ListActiveByActorAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (bindings.Count == 0)
            return; // Not every merged pair has a Telegram binding to move — a no-op, not a refusal.

        var now = DateTimeOffset.UtcNow;
        // Superseded by the merge itself, not an operator's own reasoned revoke (action B) — the system
        // action Revoke() already uses for reactivation-supersede, carrying no operator and no reason.
        foreach (var binding in bindings)
            binding.Revoke(now);

        var survivorActorId = PlatformActorId.From(command.SurvivorAccountId);
        // ListActiveByActorAsync's own contract (DEC-132) guarantees at most one active binding for an
        // actor — but two people COULD each hold a stale, already-revoked extra row; only the first
        // (newest-activation, per the repository's ordering) is the one that was actually a working
        // sign-in and so the one DEC-137 §4 moves.
        var toTransfer = bindings[0];
        var survivorBinding = PlatformTelegramBinding.IssueActiveForMerge(
            survivorActorId, toTransfer.TelegramUserId!.Value, toTransfer.TelegramChatId!.Value, now);
        await _repository.AddAsync(survivorBinding, cancellationToken).ConfigureAwait(false);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
