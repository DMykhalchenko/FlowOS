// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record ReassignAttendanceParticipantsOnClientsMergedCommand(TenantId TenantId, ClientId SurvivorClientId, ClientId RetiredClientId);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: every part the retired client holds on a still-open
// occurrence moves onto the survivor, as the account-merge step (#6092) does for an actor. Re-runnable: it reads the still-open
// occurrences fresh, so a redelivery finds nothing left. An occurrence where both already hold a part is skipped (the survivor's
// stays), and a sealed one is a published record and out of scope, exactly as there.
public sealed class ReassignAttendanceParticipantsOnClientsMergedHandler
{
    private readonly IActOccurrenceRepository _repository;

    public ReassignAttendanceParticipantsOnClientsMergedHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(ReassignAttendanceParticipantsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var retiredSubject = TrustSubjectRef.From(command.TenantId, command.RetiredClientId);
        var survivorSubject = TrustSubjectRef.From(command.TenantId, command.SurvivorClientId);

        var occurrences = await _repository
            .FindOpenOrClosingByParticipantSubjectAsync(retiredSubject, cancellationToken)
            .ConfigureAwait(false);
        if (occurrences.Count == 0)
            return 0;

        var moved = 0;
        foreach (var occurrence in occurrences)
        {
            if (occurrence.Parts.Any(p => p.Subject == survivorSubject))
                continue;

            occurrence.ReassignParticipantSubject(retiredSubject, survivorSubject);
            moved++;
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return moved;
    }
}
