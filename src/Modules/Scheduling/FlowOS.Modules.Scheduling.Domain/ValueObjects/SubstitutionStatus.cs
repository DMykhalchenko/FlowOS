// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// Persisted as a STRING (EF HasConversion<string>), so values may be added or reordered freely (AGENTS.md → enum persisted by ordinal).
// DEC-255 D21-S3/S4: a teacher is asked and the request is Pending until she Accepts or Declines, or a sweeper Expires it at its deadline.
// Cancelled is the host's withdrawal of a Pending request to ask another teacher — without it two requests for one class could stand at once.
public enum SubstitutionStatus
{
    Pending,
    Accepted,
    Declined,
    Expired,
    Cancelled,
}
