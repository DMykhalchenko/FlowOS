// SPDX-License-Identifier: Apache-2.0
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// A row of «Потребує дії»: the item plus the name of the class it is about. The item stores a pointer, never the
// subject's state (INV of #7349), so the name is read here, at display time.
// `Pill` — what the row's tinted pill says when it is not the item type's short verb: the student's own unpaid booking says the sum («350 ₴», board ActualStudent), a #8215 projection.
// `RequestId` — the hosting request a «Підтвердити заняття» row is about (D21-K1, #7431 S6d): that row opens the studio's sheet, not a class.
// Note — the quiet second text of a row on a wide screen: the space of a «Відбій не надійшов» (board DeskActualAlarmUnended, #10559). AlarmSince — the moment that space's alarm began (#10636).
// OverpaidKopecks — how much an over-settled order holds above what it was worth (#10937 H6, only on OverSettled; the name is PayerName).
// PayerName — «Ірина Ш.» and OwedKopecks — what is still owed, only on an unpaid booking (PaymentAwaiting): the host's row names WHO has not paid, its sheet says how much (bug #9021).
public sealed record ActionItemRow(ActionItemDto Item, string? Title, Guid? SlotId, string? Pill = null, Guid? RequestId = null, string? PayerName = null, long? OwedKopecks = null, DateTimeOffset? BookedAtUtc = null, string? Note = null, DateTimeOffset? AlarmSince = null, long? OverpaidKopecks = null, long? RefundKopecks = null,
    // #11783 — the whole price of an unpaid booking's order, only when part of it is already paid: the row then says «частково, ще X» and the sheet «ще X з Y».
    long? OrderAmountKopecks = null,
    // D52-X63l — a request for a session has no date: the days it names stand where a class row has its time.
    string? WhenText = null)
{
    // A row opens a sheet when there is something to open: a class, a hosting request, or whatever `ActionItemSheets.KindOf` names. Anything else says its verb and is not a control
    // (#7311 slice 2). Asked of KindOf and not listed here: a second list of kinds left «Повернути» of an owed refund a pill that nothing happened on (#11653).
    public bool IsControl => SlotId is not null || RequestId is not null || ActionItemSheets.KindOf(this) != ActionItemSheetKind.None;
}

// «Потребує дії» (D14-H1, #7311): the open items the person can act on now. The list is the screen's single source —
// the badge of «Вхідні» counts through the same handler, so the number and the list cannot disagree (D24-Q14).
public interface IActionItemsClient
{
    Task<IReadOnlyList<ActionItemRow>> GetOpenAsync(Guid actorId, CancellationToken cancellationToken);

    /// <summary>The newest closed items, newest first — the informational rows of «Події» (D14-H8): it happened, nothing is left to do.</summary>
    Task<IReadOnlyList<ActionItemRow>> GetClosedAsync(Guid actorId, int take, CancellationToken cancellationToken);

    /// <summary>«Прибрати» on the sheet of an unpaid booking (#9210): the host clears the item without taking a payment. False when the person cannot see that item.</summary>
    Task<bool> DismissAsync(Guid actorId, Guid itemId, CancellationToken cancellationToken);
}
