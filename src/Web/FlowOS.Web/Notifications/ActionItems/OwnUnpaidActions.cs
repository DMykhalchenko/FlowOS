// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;

namespace FlowOS.Web.Notifications.ActionItems;

/// <summary>
/// #8215 (owner 2026-10-21, registry 13) — a student's OWN unpaid booking is an action they can take, so «Потребує дії» lists it («₴ · вт 10:00 · Mat Pilates · 350 ₴», board
/// ActualStudent) instead of saying nothing waits while the class below asks to be paid. The student has no stored action item for it (the payment item is the space's), so the
/// row is a projection of the booking — it is there while the booking is unpaid and gone the moment it is paid, with no item to close.
/// </summary>
internal static class OwnUnpaidActions
{
    /// <summary>#11449 (F4) — merged by the query's own keys (deadline, class start), not appended after every stored row.</summary>
    public static IReadOnlyList<ActionItemRow> MergeInto(IReadOnlyList<ActionItemRow> stored, IEnumerable<IEventFeedItem> bookings, DateTimeOffset now, CultureInfo culture) =>
        ActionRowOrder.Merge(stored, [.. bookings
            .Where(i => StudentOwnPayRow.IsOwed(i, now))
            .Where(i => !stored.Any(r => r.SlotId == i.Id && r.Item.Type == ActionItemType.PaymentAwaiting))
            .DistinctBy(i => i.Id)
            .Select(i => new ActionItemRow(
                new ActionItemDto(
                    i.Id, ActionItemType.PaymentAwaiting, ActionItemSubjectKind.Booking, i.BookingId!.Value, i.PayByUtc, now, i.StartUtc, ActionItemStatus.Open, null, ForSpace: false, TenantId: null),
                i.Title, i.Id, $"{ClassMoneyText.Sum(i.PaymentDueKopecks!.Value, culture)} ₴"))]);
}
