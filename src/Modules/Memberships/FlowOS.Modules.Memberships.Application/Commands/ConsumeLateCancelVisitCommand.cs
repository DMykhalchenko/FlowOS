// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Commands;

// DEC-420 (#10849) — a participant's own cancellation after the studio's window keeps the payment (DEC-274) and, for a booking
// paid from a membership, takes one visit from it. The booking id is the visit's dedupe key (a cancelled booking never gets an
// attendance, so the two keys never meet), which is what makes a redelivery take nothing more.
public sealed record ConsumeLateCancelVisitCommand(
    TenantId TenantId,
    MembershipId MembershipId,
    Guid BookingId,
    DateOnly StudioToday,
    MembershipClientId? VisitorClientId = null);

public sealed class ConsumeLateCancelVisitHandler
{
    private readonly IMembershipRepository _repository;
    private readonly TimeProvider _clock;

    public ConsumeLateCancelVisitHandler(IMembershipRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    // Returns whether a visit was taken. False is a normal answer, never a failure of the outbox row: an unlimited membership has
    // nothing to take; a membership that is already spent, past its term, paused or not yet started cannot give one, and a
    // cancellation must not stay undeliverable for that; a repeat for the same booking takes nothing.
    public Task<bool> HandleAsync(ConsumeLateCancelVisitCommand command, CancellationToken cancellationToken)
        => MembershipConflict.RunAsync(async () =>
        {
            var membership = await _repository.FindAsync(command.MembershipId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (membership is null || membership.IsUnlimited)
                return false;

            try
            {
                var taken = membership.TryConsumeVisit(command.BookingId, command.BookingId, command.StudioToday, _clock.GetUtcNow(), command.VisitorClientId);
                if (taken)
                    await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return taken;
            }
            catch (InvalidOperationException ex) when (ex.Message is "membership.expired" or "membership.frozen" or "membership.visits_exhausted" or "membership.not_yet_valid" or "membership.not_a_member")
            {
                return false;
            }
        });
}
