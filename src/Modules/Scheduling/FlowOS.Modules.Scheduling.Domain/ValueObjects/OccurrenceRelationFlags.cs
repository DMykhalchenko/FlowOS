// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-377 — the personal relations a person has to one occurrence. Persisted by number, so a value goes at the END and carries
// its number in the source. The relations through a space or a follow (owner, administrator, hall owner, follows) are not here
// on purpose: they are an edge and a selection, never a row per person per occurrence.
[Flags]
public enum OccurrenceRelationFlags
{
    None = 0,
    Leads = 1,
    Booked = 2,
    Waitlisted = 4,
}
