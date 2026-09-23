// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Modules.Practitioner.Application.Commands;

// #6090, DEC-137 §4/§6 — this module's IOutboxEventHandler-driven step of the orchestrated,
// re-runnable account merge. Idempotent by construction, same shape as the sibling Telegram-binding
// step (#6113): reads the retired account's profile fresh on every call, so a redelivery of the same
// PlatformAccountsMerged (at-least-once, ADR-0015) finds nothing left to move and no-ops.
public sealed class MovePractitionerProfileOnMergeHandler
{
    private readonly IPractitionerProfileRepository _repository;

    public MovePractitionerProfileOnMergeHandler(IPractitionerProfileRepository repository) =>
        _repository = repository;

    public async Task HandleAsync(MovePractitionerProfileOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredActorId = PlatformActorId.From(command.RetiredAccountId);
        var retired = await _repository.FindByActorAsync(retiredActorId, cancellationToken).ConfigureAwait(false);
        if (retired is null)
            return; // Not every merged pair has a practitioner profile to move — a no-op, not a refusal.

        var survivorActorId = PlatformActorId.From(command.SurvivorAccountId);
        var survivor = await _repository.FindByActorAsync(survivorActorId, cancellationToken).ConfigureAwait(false);
        // DEC-137 §4/§5: the Web-layer pre-check (IPractitionerProfileConflictProbe, UsersAdminClient)
        // already refuses a merge before it starts when both accounts hold a profile — so this should be
        // unreachable in the ordinary path. It stays a hard refusal here too, never a silent pick, in
        // case that pre-check and this at-least-once redelivery ever observe different data.
        if (survivor is not null)
            throw new InvalidOperationException("practitioner.profile_conflict_on_merge");

        retired.MoveToActor(survivorActorId);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
