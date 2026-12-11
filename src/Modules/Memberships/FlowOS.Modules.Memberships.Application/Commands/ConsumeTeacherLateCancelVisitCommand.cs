// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// #12666 (owner, 2026-12-11) — a student's cancellation after the teacher's window of a booking made on the teacher's own abonement takes one visit from it,
// as a studio membership does (DEC-420). ClassOwnerId is the owner of the class as the caller read it from the slot; the abonement is found by that id.
// The booking id is the visit's dedupe key (a cancelled booking never gets an attendance, so the keys never meet), so a redelivery takes nothing more.
public sealed record ConsumeTeacherLateCancelVisitCommand(
    PlatformActorId ClassOwnerId,
    MembershipId MembershipId,
    Guid BookingId,
    DateOnly Today);

public sealed class ConsumeTeacherLateCancelVisitHandler
{
    private readonly ITeacherMembershipRepository _repository;
    private readonly TimeProvider _clock;

    public ConsumeTeacherLateCancelVisitHandler(ITeacherMembershipRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    // Returns whether a visit was taken. False is a normal answer, never a failure of the outbox row: an unlimited abonement has nothing to take; one that
    // is spent, past its term, paused or not yet started cannot give one, and a cancellation must not stay undeliverable for that; a repeat takes nothing.
    public Task<bool> HandleAsync(ConsumeTeacherLateCancelVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.ClassOwnerId, cancellationToken).ConfigureAwait(false);
            if (membership is null || membership.IsUnlimited)
                return false;

            try
            {
                var taken = membership.TryRedeemVisit(command.BookingId, command.ClassOwnerId, command.Today, _clock.GetUtcNow());
                if (taken)
                    await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return taken;
            }
            catch (InvalidOperationException ex) when (ex.Message is "membership.expired" or "membership.frozen" or "membership.visits_exhausted" or "membership.not_yet_valid")
            {
                return false;
            }
        });
}
