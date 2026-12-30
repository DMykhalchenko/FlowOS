// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// #8215 / #12800 — which of a student's own bookings stand in «Потребує дії» as «оплатити»: one that still owes money and can be paid on screen. A booking whose payee has
// no online rail is paid at the place (the space marks it), so listing it as an action leaves the student a row with no way to act on it. The three answers of a class row about
// such a booking live here, apart from the pages that draw it, so the feed and the calendar cannot disagree and a test can state them.
internal static class StudentOwnPayRow
{
    internal static bool IsOwed(IEventFeedItem item, DateTimeOffset now) =>
        item.BookingId.HasValue
        && item.PaymentMark == BookingPaymentMark.AwaitingPayment
        && item.PaymentDueKopecks is > 0
        && !item.PayOnSiteOnly
        && item.EndUtc > now;

    // The class row's alert «Оплатіть до … · 300 ₴» and the «Оплатити» swipe: only for a booking that can be paid on screen.
    internal static bool AsksForPayment(IEventFeedItem item, DateTimeOffset now) =>
        item is { PaymentMark: BookingPaymentMark.AwaitingPayment, PaymentDueKopecks: > 0, PayOnSiteOnly: false } && item.EndUtc > now;

    internal static bool OffersPaySwipe(IEventFeedItem item) =>
        item.PaymentMark == BookingPaymentMark.AwaitingPayment && !item.PayOnSiteOnly;

    // Board ActualStudentOnSite: a booking whose money is handed over at the place has no alert; its quiet line says «Оплата на місці · 300 ₴».
    internal static bool IsPaidAtThePlace(IEventFeedItem item, DateTimeOffset now) =>
        item is { PayOnSiteOnly: true, PaymentMark: BookingPaymentMark.AwaitingPayment, PaymentDueKopecks: > 0 } && item.EndUtc > now;

    internal static string? OnSiteNote(IEventFeedItem item, DateTimeOffset now, IStringLocalizer<PublicResource> localizer, CultureInfo culture) =>
        IsPaidAtThePlace(item, now)
            ? string.Format(culture, localizer["ClassRow.NoteOnSite"].Value, ClassMoneyText.Sum(item.PaymentDueKopecks!.Value, culture))
            : null;
}
