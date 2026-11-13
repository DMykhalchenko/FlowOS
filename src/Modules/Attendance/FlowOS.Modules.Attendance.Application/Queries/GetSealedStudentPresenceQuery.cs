// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #7398 — who was present as a Student at a SEALED class, as plain identities: the read the Gamification consumer counts visits from
// (DEC-248 item 8). Presence only (D20-R7, RES-007): never the teacher or the host, never what anyone signalled about the class — the
// reader receives no part, no subject reference and no signal, so it cannot count one even by mistake.
public sealed record GetSealedStudentPresenceQuery(ActOccurrenceId OccurrenceId);

// IsPlatformRooted is false for DEC-057's tenant-local surrogate: Subject is then the walk-in's CRM ClientId, never a PlatformActorId.
public sealed record PresentStudent(Guid Subject, bool IsPlatformRooted);

public sealed record SealedStudentPresence(Guid SlotId, IReadOnlyList<PresentStudent> Present);

public sealed class GetSealedStudentPresenceQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetSealedStudentPresenceQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    // Null for a class that does not exist or is not sealed: presence before the seal is not a visit yet.
    public async Task<SealedStudentPresence?> HandleAsync(GetSealedStudentPresenceQuery query, CancellationToken cancellationToken)
    {
        // The act knows its studio; null is both «no studio» (DEC-364) and «no such act», and the read below tells them apart.
        var tenantId = await _repository.FindTenantOfAsync(query.OccurrenceId, cancellationToken).ConfigureAwait(false);
        var occurrence = await _repository.FindAsync(query.OccurrenceId, tenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null || occurrence.Status != OccurrenceStatus.Sealed)
            return null;

        var present = occurrence.Parts
            .Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject is not null)
            .Select(p => p.Subject!.Value)
            .Distinct()
            .Select(s => new PresentStudent(s.Opaque, s.IsPlatformRooted))
            .ToList();

        return new SealedStudentPresence(occurrence.SlotId.Value, present);
    }
}
