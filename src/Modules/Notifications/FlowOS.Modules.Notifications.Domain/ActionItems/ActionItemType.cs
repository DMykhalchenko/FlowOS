// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Persisted as a string, so a value may be added anywhere.
public enum ActionItemType
{
    MarkAttendance,
    RefundOwed,
    TakeSeat,

    // «Оплата очікується» (A7, #7329): a booking whose order still owes money, for the space to chase. Opened by OrderCreated
    // (which carries the deadline, #7323), closed by the payment that settles it or by the lapse of the obligation.
    PaymentAwaiting,
}
