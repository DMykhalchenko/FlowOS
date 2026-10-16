// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Persisted as a string, so a value may be added anywhere. «Payment awaiting» (A7, #7329) is not here
// because no event exists to hang it on until chain C's #7323.
public enum ActionItemType
{
    MarkAttendance,
    RefundOwed,
    TakeSeat,
}
