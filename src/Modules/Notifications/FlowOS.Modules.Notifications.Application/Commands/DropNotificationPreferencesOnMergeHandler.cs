// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

public sealed class DropNotificationPreferencesOnMergeHandler
{
    // The recipient scheme this module shares with the Web layer (NotificationsAdminClient's
    // ParseTypedId): a platform-actor-addressed preference row is "actor:<guid>", never bare.
    private const string ActorRecipientPrefix = "actor:";

    private readonly INotificationPreferenceRepository _repository;

    public DropNotificationPreferencesOnMergeHandler(INotificationPreferenceRepository repository) =>
        _repository = repository;

    public async Task HandleAsync(DropNotificationPreferencesOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredRecipientId = ActorRecipientPrefix + command.RetiredAccountId;
        var retiredPreferences = await _repository
            .GetByRecipientAcrossTenantsAsync(retiredRecipientId, cancellationToken)
            .ConfigureAwait(false);
        if (retiredPreferences.Count == 0)
            return; // Not every merged pair has a retired-side preference row to drop — a no-op, not a refusal.

        // Reads the retired rows fresh on every call and deletes exactly what is still there, so a
        // redelivery of the same PlatformAccountsMerged (at-least-once, ADR-0015) finds nothing left the
        // second time and no-ops — the same idempotency shape DEC-137 §6 requires of every sibling consumer.
        // The survivor's own rows are never read or touched: this step is a drop, not a move.
        await _repository.RemoveRangeAsync(retiredPreferences, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
