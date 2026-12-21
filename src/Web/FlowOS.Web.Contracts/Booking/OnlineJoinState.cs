// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

// #6978 / DEC-163 — what the guarded join-link read answers. "Not available" is ONE answer for every reason
// the viewer may not see the link (no such class, not online, not their class, not enrolled): a distinct answer
// per reason would tell a stranger which class ids are online and who is enrolled in them.
public enum OnlineJoinState
{
    NotAvailable = 0,
    NotYetOpen = 1,
    Revealed = 2,
    Closed = 3,
}
