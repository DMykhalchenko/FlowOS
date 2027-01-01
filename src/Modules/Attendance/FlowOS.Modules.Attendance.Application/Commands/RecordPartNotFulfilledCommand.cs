// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// ScheduledStartAt: the UTC start time of the session slot — used to enforce the
// no-show window (DEC-027, #1315). The caller (API/job) owns this value.
public sealed record RecordPartNotFulfilledCommand(
    TenantId? TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef RecordedBy,
    ActRole Role,
    DateTimeOffset ScheduledStartAt,
    TrustSubjectRef? Subject = null,
    bool ActingAsHost = false);

public sealed class RecordPartNotFulfilledHandler
{
    private readonly IActOccurrenceRepository _repository;

    private readonly TimeProvider _clock;

    public RecordPartNotFulfilledHandler(IActOccurrenceRepository repository, TimeProvider clock)
    {
        _repository = repository;
        _clock = clock;
    }

    public async Task HandleAsync(RecordPartNotFulfilledCommand command, CancellationToken cancellationToken)
    {
        if (!AttendanceWindowPolicy.Default.IsNoShowRecordingAllowed(command.ScheduledStartAt, _clock.GetUtcNow()))
            throw new InvalidOperationException("attendance.window_not_expired");

        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RecordPartNotFulfilled(command.RecordedBy, command.Role, command.Subject, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
