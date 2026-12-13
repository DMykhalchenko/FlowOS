// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// #8215 / #12800 — which of a student's own bookings stand in «Потребує дії» as «оплатити»: one that still owes money and can be paid on screen. A booking whose payee has
// no online rail is paid at the place (the space marks it), so listing it as an action leaves the student a row with no way to act on it.
internal static class StudentOwnPayRow
{
    internal static bool IsOwed(IEventFeedItem item, DateTimeOffset now) =>
        item.BookingId.HasValue
        && item.PaymentMark == BookingPaymentMark.AwaitingPayment
        && item.PaymentDueKopecks is > 0
        && !item.PayOnSiteOnly
        && item.EndUtc > now;
}
