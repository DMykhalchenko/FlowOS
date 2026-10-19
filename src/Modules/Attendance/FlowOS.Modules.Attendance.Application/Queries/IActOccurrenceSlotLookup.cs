// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// The class (slot id) each of a SET of occurrences belongs to, in one round-trip and across tenants, without loading the
// aggregate — a screen that lists rows about occurrences wants the class's name and not three collections per row. An
// occurrence that does not exist is absent from the result.
public interface IActOccurrenceSlotLookup
{
    Task<IReadOnlyDictionary<ActOccurrenceId, Guid>> GetSlotIdsAsync(
        IReadOnlyCollection<ActOccurrenceId> ids, CancellationToken cancellationToken);
}
