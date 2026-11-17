// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

/// <summary>D20-L1/L2 (DEC-246): adds the minutes of one attended class (<paramref name="OccurrenceId"/>) to an enrolment on an Hours plan. Called by the
/// Web handler that closes a plan from <c>OccurrenceSealed</c>; the occurrence is the idempotency key, so a redelivery adds nothing.</summary>
public sealed record RecordEnrollmentHoursCommand(PlanOwner Owner, EnrollmentId EnrollmentId, Guid OccurrenceId, int Minutes);

public sealed class RecordEnrollmentHoursHandler
{
    private readonly IEnrollmentRepository _repository;
    private readonly TimeProvider _clock;
    public RecordEnrollmentHoursHandler(IEnrollmentRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<EnrollmentProgressView> HandleAsync(RecordEnrollmentHoursCommand command, CancellationToken cancellationToken)
    {
        var enrollment = await _repository.FindAsync(command.EnrollmentId, command.Owner, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("enrollment.not_found");

        if (enrollment.RecordHours(command.OccurrenceId, command.Minutes, _clock.GetUtcNow()))
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return EnrollmentProgressView.From(enrollment);
    }
}
