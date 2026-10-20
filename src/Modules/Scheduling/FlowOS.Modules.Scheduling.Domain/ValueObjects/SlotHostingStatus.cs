// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// Persisted as a STRING (EF HasConversion<string>), so values may be added or reordered freely without the
// ordinal-renumber hazard an int-persisted enum carries (AGENTS.md). The lifecycle of a hosting request
// (DEC-249 D21-K1): a teacher's request Pending until the studio Confirms or Declines, either side Cancels
// while Pending, or a sweeper Expires it at the class start (DEC-255 D21-K11).
public enum SlotHostingStatus
{
    Pending,
    Confirmed,
    Declined,
    Cancelled,
    Expired,
}
