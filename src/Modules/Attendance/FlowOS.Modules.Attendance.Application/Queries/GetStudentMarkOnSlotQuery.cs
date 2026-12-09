// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// D52-X76 / #10828 layer 4 — what the attendance record says about ONE student on ONE class, for the student's own sheet of a class that has begun
// («Відмітка: є / немає»). Only the part of THIS subject is read: no other participant, no roster, no count leaves the handler.
// The tenant is the class's own (null for a class with no studio), so an occurrence of another studio is never found for this slot.
public sealed record GetStudentMarkOnSlotQuery(SlotId SlotId, TenantId? TenantId, TrustSubjectRef Subject);

// Append-only: the value is not persisted today, but a caller may switch on the numbers.
public enum StudentMark
{
    // No occurrence is open for the class, it is still open or closing, or the person's part is still waiting for an answer: nothing to say yet.
    NotYet = 0,
    Present = 1,
    // The class was sealed and the person was not marked present (no part, or a part that was not fulfilled).
    Absent = 2,
}

public sealed class GetStudentMarkOnSlotQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetStudentMarkOnSlotQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<StudentMark> HandleAsync(GetStudentMarkOnSlotQuery query, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindBySlotAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return StudentMark.NotYet;

        var part = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == query.Subject);
        return part?.Fulfilment switch
        {
            PartFulfilment.Present => StudentMark.Present,
            PartFulfilment.NotFulfilled => StudentMark.Absent,
            _ => occurrence.Status == OccurrenceStatus.Sealed ? StudentMark.Absent : StudentMark.NotYet,
        };
    }
}
