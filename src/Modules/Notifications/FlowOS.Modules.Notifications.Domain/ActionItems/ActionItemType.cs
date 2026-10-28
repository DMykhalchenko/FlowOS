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

    // «Приєднатися» (D17-O2, #7376): a confirmed booking on an online class, shown from 15 minutes before the start until the class ends.
    // Opened by BookingConfirmed, closed by BookingCancelled and by the lapse of its deadline. The host and the instructor see the same
    // action as «Відкрити»; the type does not change, only who holds it.
    JoinOnline,

    // «Підтвердити заняття» (DEC-249 D21-K1, #7422): a teacher asked to run a class in THIS studio, and the studio
    // has to answer «Підтвердити / Відхилити». Opened by SlotHostingRequestSent while the request is still Pending,
    // closed by its confirmation/decline/cancellation, and by the lapse of its deadline (the class start).
    SlotHostingRequest,

    // «Обрати новий час» (D52-R15, DEC-385, #7347): a class was moved after an alarm outlasted its space's threshold and the host has to choose the new
    // time. Opened by ClassMovedPending, closed by the new time (ClassNewTimeChosen) or by the class being cancelled. No deadline: nothing lapses, the
    // class waits. Addressed to the space, or — for a class with no studio — to the practitioner who owns it.
    MovedClass,

    // «Додайте адресу заняття» (INV-SCH-020, #8950): an in-person class with no studio was made before the rule and has no place, and its owner has to give it one.
    // Opened by the clock for such a class (not by an event: it exists already), closed by ClassPlaceSet or by the class being cancelled. No deadline. Addressed to
    // the practitioner who owns it — a class with no studio has no space.
    ClassPlace,
}
