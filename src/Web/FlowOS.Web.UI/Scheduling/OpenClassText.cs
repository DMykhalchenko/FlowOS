// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

// #13836 — the sentences of the sheet of a class not booked yet, in the words the web's sheet uses. Dates follow the app's language, not the device's (BookedClassText).
internal static class OpenClassText
{
    public static string Day(DateTimeOffset at, StudioTime time) => time.ToDisplay(at).ToString("d MMMM", CultureInfo.CurrentUICulture);

    // Boards EventStudentCancelled, EventStudentOngoing, EventStudentPast; null while the class is ahead.
    public static string? ClosedEyebrow(OpenClassDto open, StudioTime time, IStringLocalizer<PublicResource> localizer, DateTimeOffset now) =>
        open.IsCancelled ? localizer["EventStudent.StateCancelled"].Value
        : now < open.StartUtc ? null
        : now < open.EndUtc ? string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.StateOngoing"].Value, time.ToDisplay(open.EndUtc).ToString("HH:mm", CultureInfo.CurrentUICulture))
        : localizer["EventStudent.StatePast"].Value;

    public static string? CancelLine(OpenClassDto open, StudioTime time, IStringLocalizer<PublicResource> localizer) =>
        open.FreeCancelUntilUtc is { } until ? string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.CancelFreeUntil"].Value, BookedClassText.FreeUntilText(until, open.StartUtc, time)) : null;

    // One fact about the money; «на місці» stands in the price row and is not said twice (board DetailPayOnSite).
    public static string? PayLine(OpenClassDto open, IStringLocalizer<PublicResource> localizer) => open.Payment switch
    {
        OpenClassPayment.Membership => localizer["Detail.PayFactMembership"].Value,
        OpenClassPayment.FirstFree => localizer["Detail.PayFactTrial"].Value,
        OpenClassPayment.Online => localizer["Detail.PayFactOnline"].Value,
        // With a coupon the price row already says it.
        OpenClassPayment.OnlineOrAtThePlace when open.Coupon is null => localizer["EventStudent.CouponAnyWay"].Value,
        _ => null,
    };

    // What the place costs this person without a membership (board EventQueue).
    public static long? OwnPriceKopecks(OpenClassDto open) => open.FirstPriceKopecks ?? open.Coupon?.PriceKopecks ?? open.PriceKopecks;

    // Board TakeSeat: «до 18:00», with the day when it is not today.
    public static string HeldUntil(OpenClassOffer offer, StudioTime time, IStringLocalizer<PublicResource> localizer)
    {
        var until = time.ToDisplay(offer.ExpiresAtUtc);
        return string.Format(CultureInfo.CurrentUICulture, localizer["Detail.TakeSeat.Until"].Value, until.ToString(until.Date == time.Today ? "HH:mm" : "ddd HH:mm", CultureInfo.CurrentUICulture));
    }

    public static string ShortDay(DateTimeOffset at, StudioTime time, IStringLocalizer<PublicResource> localizer) =>
        time.ToDisplay(at) is var day && day.Date == time.Today ? localizer["Detail.JoinToday"].Value : day.ToString("ddd, d MMM", CultureInfo.CurrentUICulture);

    // The way the booking will be settled; the app holds the seat and the payment follows, so a choice is «після».
    public static string? SeatPay(OpenClassDto open, IStringLocalizer<PublicResource> localizer) => open.Payment switch
    {
        OpenClassPayment.None => null,
        OpenClassPayment.Membership => localizer["Detail.PayFromMembership"].Value,
        OpenClassPayment.FirstFree => localizer["Detail.PayFactTrial"].Value,
        OpenClassPayment.Online => localizer["Detail.PayNow"].Value,
        _ => localizer["Detail.PayAfter"].Value,
    };

    // Board DetailContactLine: who will see the phone after the booking.
    public static string? PhoneLine(OpenClassDto open, IStringLocalizer<PublicResource> localizer)
    {
        var space = open.PhoneSeenBySpace is { } name ? string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.ContactSpace"].Value, name) : null;
        return (space, open.PhoneSeenByTeacher) switch
        {
            ({ } s, { } t) => string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.ContactLineBoth"].Value, s, t),
            ({ } s, null) => string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.ContactLineSpace"].Value, s),
            (null, { } t) => string.Format(CultureInfo.CurrentUICulture, localizer["EventStudent.ContactLineTeacher"].Value, t),
            _ => null,
        };
    }
}
