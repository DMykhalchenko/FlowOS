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

    // «Підтвердити оренду» (D18-H1, #7360): a teacher asked for a window of a hall and the host has to answer. Opened by HallRentalRequested
    // while the request is still Pending, closed by its confirmation, decline or cancellation.
    HallRentalRequest,
}
