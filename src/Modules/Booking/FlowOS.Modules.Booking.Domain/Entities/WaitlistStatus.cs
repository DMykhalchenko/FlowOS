// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

// Persisted by ORDINAL — append-only, numbers written out (AGENTS.md → Code Conventions).
public enum WaitlistStatus
{
    Queued = 0,
    Promoted = 1,
    Removed = 2,
    Accepted = 3
}
