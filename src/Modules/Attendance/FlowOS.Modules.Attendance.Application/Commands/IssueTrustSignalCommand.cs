// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record IssueTrustSignalCommand(
    TenantId TenantId,
    ActOccurrenceId OccurrenceId,
    TrustSubjectRef Signaller,
    TrustSubjectRef Subject,
    ActRole EdgeKind,
    TrustSentiment Sentiment);

public sealed class IssueTrustSignalHandler
{
    private readonly IActOccurrenceRepository _repository;

    public IssueTrustSignalHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(IssueTrustSignalCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.IssueTrustSignal(command.Signaller, command.Subject, command.EdgeKind, command.Sentiment, DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
