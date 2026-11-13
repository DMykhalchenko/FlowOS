// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Booking.Domain.Entities;

// DEC-405 (#10302) — what a PAID booking becomes when the class is cancelled, chosen by the person who cancels it.
// Persisted by ordinal: the values are written out and only ever appended to. A booking with no choice is a Refund.
public enum ClassCancelOutcome
{
    Refund = 0,
    OneClassMembership = 1,
    Move = 2,
}
