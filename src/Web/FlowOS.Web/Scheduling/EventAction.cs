// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

[Flags]
public enum EventAction
{
    None = 0,
    MessageAll = 1,
    Edit = 2,
    ReplaceLeader = 4,
    CancelClass = 8,
    CancelRental = 16,
    CancelOwnBooking = 32,
    MessageLeader = 64,
    LeaveQueue = 128,
    Book = 256,
    Unfollow = 512,
    ReportLeaderCannotCome = 1024,
}
