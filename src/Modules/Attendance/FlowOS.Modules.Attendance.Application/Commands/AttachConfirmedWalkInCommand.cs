// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-148 rule 1 (#6362) — the conductor adds a person who confirmed a code sent to their own phone. The caller
// verifies the code; ConfirmedAt is when it was verified.
// MembershipId (#6398) — the membership covering this walk-in, resolved by the caller once at admission; null
// for pay-per-class. Fed to Seal via SealedPresence so a phone-added walk-in draws a visit like a booking does.
public sealed record AttachConfirmedWalkInCommand(
    TenantId TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Student,
    TrustSubjectRef RecordedBy,
    DateTimeOffset ConfirmedAt,
    Guid? MembershipId = null,
    bool ActingAsHost = false);

public sealed class AttachConfirmedWalkInHandler
{
    private readonly IActOccurrenceRepository _repository;

    public AttachConfirmedWalkInHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(AttachConfirmedWalkInCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.AttachConfirmedWalkIn(command.Student, command.RecordedBy, command.ConfirmedAt, command.MembershipId, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
