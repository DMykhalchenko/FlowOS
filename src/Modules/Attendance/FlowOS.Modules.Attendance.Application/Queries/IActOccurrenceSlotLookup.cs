// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// The class (slot id) each of a SET of occurrences belongs to, in one round-trip and across tenants, without loading the
// aggregate — a screen that lists rows about occurrences wants the class's name and not three collections per row. An
// occurrence that does not exist is absent from the result.
//
// CROSS-TENANT BY DESIGN (a studio-less occurrence has no tenant at all, DEC-364), and safe only on one precondition: the ids come from
// rows the caller was ALREADY allowed to read (the person's own action items). It is not a way to find an occurrence by guessing an id,
// and a caller must not feed it ids from a request.
public interface IActOccurrenceSlotLookup
{
    Task<IReadOnlyDictionary<ActOccurrenceId, Guid>> GetSlotIdsAsync(
        IReadOnlyCollection<ActOccurrenceId> ids, CancellationToken cancellationToken);
}
