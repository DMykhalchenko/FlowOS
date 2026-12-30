// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

// #13825 — every sentence of the booked sheet and of its cancellation step (boards EventStudentBooked, EventStudentUnpaid, EventStudentBookedOnSite, EventStudentBookedMembership, BookedCancel*).
// EventDetail and the app's BookedClass both read them here, so one booking cannot be told two ways.
public sealed class BookedClassText(BookedClassDto booked, StudioTime time, IStringLocalizer<PublicResource> localizer, DateTimeOffset now)
{
    // The language, not the device: in the app the two differ (a phone in English, the app in Ukrainian), and a date is read with the words around it.
    private static CultureInfo Culture => CultureInfo.CurrentUICulture;

    public bool CanCancel => now < booked.StartUtc;

    // D52-X70 (#12332): the booking was moved after the deadline of the class it left, so this class's own deadline returns nothing.
    public bool BarredByLateMove => booked.MovedLate && CanCancel;

    // The window has passed but the class has not begun: the same key, worded «без повернення» (D26-K4).
    public bool WithoutRefund => CanCancel && (BarredByLateMove || now >= booked.FreeCancelUntilUtc);

    // #7362 — a class held by an air alarm that has not ended says «тривога» in place of the count to a start that is behind it.
    public bool InAlarm => booked.InAlarm && booked.EndUtc > now;

    public string When => InAlarm ? localizer["ClassRow.StateAlarm"].Value : Countdown;

    // «через 45 хв» · «через 3 год» · «через 2 дні»: the count to the start, in the unit that reads best.
    private string Countdown
    {
        get
        {
            var left = booked.StartUtc - now;
            if (left < TimeSpan.FromMinutes(1))
                return localizer["Detail.Booked.InMinutes", 1].Value;
            if (left < TimeSpan.FromHours(1))
                return localizer["Detail.Booked.InMinutes", (int)left.TotalMinutes].Value;
            if (left < TimeSpan.FromHours(24))
                return localizer["Detail.Booked.InHours", (int)Math.Round(left.TotalHours, MidpointRounding.AwayFromZero)].Value;
            return UkrainianPlurals.Plural(localizer, "EventFollower.InDays", (int)left.TotalDays);
        }
    }

    public bool OwesOnline => booked.Payment is { DueKopecks: not null, OnSiteOnly: false };

    public bool OwesOnSite => booked.Payment is { DueKopecks: not null, OnSiteOnly: true };

    // «Записано · через 45 хв»; while money is owed the head says «Ви записані» and is not drawn in green (EventStudentUnpaid, EventStudentBookedOnSite).
    public string Eyebrow => $"{localizer[OwesOnline || OwesOnSite ? "Detail.YouAreBooked" : "Detail.Booked.Booked"].Value} · {When}";

    // A class that is cancelled, has begun or is over (boards EventStudentCancelled, EventStudentOngoing, EventStudentPast); null while it is ahead.
    public string? ClosedEyebrow =>
        booked.IsCancelled ? localizer["EventStudent.StateCancelled"].Value
        : CanCancel ? null
        : booked.EndUtc > now ? string.Format(Culture, localizer["EventStudent.StateOngoing"].Value, time.ToDisplay(booked.EndUtc).ToString("HH:mm"))
        : localizer["EventStudent.StatePast"].Value;

    // «Оплатіть до чт 15:00 · 300 ₴» (the time alone when the deadline falls today), «Оплатіть · 300 ₴» when the booking carries no deadline (#10175).
    public string Unpaid
    {
        get
        {
            var sum = ClassMoneyText.Sum(booked.Payment?.DueKopecks ?? 0, Culture);
            if (booked.Payment?.PayByUtc is not { } due)
                return string.Format(Culture, localizer["ClassRow.AlertPay"].Value, sum);

            var local = time.ToDisplay(due);
            var when = local.Date == time.Today ? local.ToString("HH:mm", Culture) : $"{local.ToString("ddd", Culture)} {local.ToString("HH:mm", Culture)}";
            return string.Format(Culture, localizer["ClassRow.AlertPayBy"].Value, when, sum);
        }
    }

    public string? UnpaidSub => AutoCancel ?? (booked.Payment?.PayByUtc is null ? null : localizer["Detail.Booked.PayBySub"].Value);

    // #12800: the space takes the money at the place — where the money goes, in the quiet ink.
    public string OnSite => string.Format(Culture, localizer[booked.IsTrial ? "Detail.Booked.PayOnSiteFirst" : "Detail.Booked.PayOnSite"].Value, ClassMoneyText.Sum(booked.Payment?.DueKopecks ?? 0, Culture));

    // #13513: a paid class that may still be cancelled for too few bookings says when that is decided.
    public string? AutoCancel
    {
        get
        {
            if (booked is not { AutoCancelMin: { } min, AutoCancelCheckUtc: { } check } || check <= time.UtcNow)
                return null;

            var local = time.ToDisplay(check);
            return string.Format(Culture, localizer["Detail.Booked.AutoCancel"].Value, min, local.ToString("ddd", Culture), local.ToString("HH:mm", Culture));
        }
    }

    // An online class has no address to walk to: its place is the word «Онлайн», with no «Маршрут».
    public string? Address => booked.IsOnline ? localizer["Detail.FactOnline"].Value : booked.Address;

    public string? RouteHref => booked.IsOnline ? null : StudioDirections.BuildAddressUrl(booked.RoutableAddress);

    public string? ShelterHref => booked.IsOnline ? null : ShelterRoute(booked.RoutableAddress, localizer);

    // A shelter is a note in the space's declaration, not an address, so the route is a search for one near the class (DEC-359).
    public static string? ShelterRoute(string? routableAddress, IStringLocalizer<PublicResource> localizer) =>
        string.IsNullOrWhiteSpace(routableAddress) ? null
        : StudioDirections.BuildAddressUrl(string.Format(Culture, localizer["Detail.Booked.ShelterQuery"].Value, routableAddress));

    // #7673 — null for a class of one, one with no limit, and one that hides who else is in.
    public string? Others
    {
        get
        {
            if (booked.IsIndividual || booked.Capacity <= 0 || booked.Booked is not { } count)
                return null;

            var line = localizer["Detail.Booked.OthersCount", count, booked.Capacity].Value;
            var left = booked.Capacity - count;
            return left > 0 ? $"{line} · {UkrainianPlurals.Plural(localizer, "Detail.Booked.SeatsLeft", left)}" : line;
        }
    }

    public string FreeUntil => FreeUntilText(booked.FreeCancelUntilUtc, booked.StartUtc, time);

    // «15:00» on the day of the class, «13 жовт., 15:00» before it.
    public static string FreeUntilText(DateTimeOffset until, DateTimeOffset start, StudioTime time)
    {
        var local = time.ToDisplay(until);
        return local.Date == time.ToDisplay(start).Date ? local.ToString("HH:mm", Culture) : local.ToString("d MMM, HH:mm", Culture);
    }

    public bool FreeEndsOnTheDay => time.ToDisplay(booked.FreeCancelUntilUtc).Date == time.ToDisplay(booked.StartUtc).Date;

    private string WindowClosedAt => time.ToDisplay(booked.FreeCancelUntilUtc).ToString("HH:mm");

    // #12490 — each case is one sentence of the section; only a late move keeps a second line.
    public string CancelLine =>
        BarredByLateMove ? localizer["Detail.Booked.CancelMovedLate"].Value
        : WithoutRefund ? localizer["Detail.Booked.CancelNoRefund", WindowClosedAt].Value
        : localizer[FreeEndsOnTheDay ? "Detail.Booked.CancelFreeOnTheDay" : "Detail.Booked.CancelFree", FreeUntil].Value;

    public string? CancelSub => BarredByLateMove ? localizer["Detail.Booked.CancelMovedLateSub"].Value : null;

    // #10945 — what the cancellation step says about the money, by how the booking was paid (BookedCancel, BookedCancelPlan, BookedCancelUnpaid): inside the free window the card payment is returned and a
    // membership gets its visit back, after it both are kept. Anything else — nothing paid, still awaiting payment, already refunded, a payment state that was not read — says nothing about money: a refund
    // that will not come is never promised. After a late move the new class's own deadline is not named, it returns nothing (#12332).
    public string CancelConsequence => (booked.Payment?.Mark, WithoutRefund, BarredByLateMove) switch
    {
        (BookingPaymentMark.Paid, _, true) => localizer["Detail.CancelBookingMovedLateConsequence"].Value,
        (BookingPaymentMark.Membership, _, true) => localizer["Detail.CancelBookingMovedLatePlanConsequence"].Value,
        (BookingPaymentMark.Paid, false, _) => localizer["Detail.CancelBookingFreeConsequence", WindowClosedAt].Value,
        (BookingPaymentMark.Paid, true, _) => localizer["Detail.CancelBookingLateConsequence", WindowClosedAt].Value,
        (BookingPaymentMark.Membership, false, _) => localizer["Detail.CancelBookingFreePlanConsequence", WindowClosedAt].Value,
        (BookingPaymentMark.Membership, true, _) => localizer["Detail.CancelBookingLatePlanConsequence", WindowClosedAt].Value,
        _ => localizer["Detail.CancelBookingUnpaidConsequence"].Value,
    };

    public string CancelLabel => localizer[WithoutRefund ? "Detail.CancelBookingNoRefund" : "Detail.CancelBooking"].Value;

    // «ср, 14 жовт. · 19:00 · Простір Дихання» under the title of the cancellation step.
    public string CancelFacts => time.ToDisplay(booked.StartUtc).ToString("ddd, d MMM · HH:mm", Culture) + (string.IsNullOrWhiteSpace(booked.SpaceName) ? null : " · " + booked.SpaceName);

    // D52-X44: «після цього лишиться 4 з 8 · до 12 груд.»
    public string? Membership => booked.Membership is { } on
        ? localizer["EventStudent.MembershipAfter", on.LeftAfter, on.Total, on.ValidUntil.UtcDateTime.ToString("d MMM", Culture)].Value
        : null;

    // DEC-255 — the leader changed after the booking.
    public string? Leader => booked.Leader is { } o
        ? (o.OriginalLeaderName is { } was
            ? string.Format(localizer["Detail.LeaderReplaced.LeadsInstead"].Value, o.LeaderName, was)
            : string.Format(localizer["Detail.LeaderReplaced.Leads"].Value, o.LeaderName)) + " · " + localizer["Detail.LeaderReplaced.Stays"].Value
        : null;

    // DEC-409 — the planned outage inside the class, information only.
    public string? Power => booked.PowerOutage is { } p
        ? string.Format(localizer["Detail.Booked.PowerWindow"].Value, p.Windows) + (p.HasGenerator ? " · " + localizer["Detail.Booked.PowerGenerator"].Value : string.Empty)
        : null;

    // #12799 (EventStudentBookedOffer) — the offer, then the payment mark. A debt has its own block, so «awaiting» is not repeated.
    public static IReadOnlyList<string> Tags(bool trial, bool discounted, BookingPaymentMark? mark, IStringLocalizer<PublicResource> localizer)
    {
        var tags = new List<string>(2);
        if (trial)
            tags.Add(localizer[discounted ? "Detail.DiscountedTrialBadge" : "Detail.TrialBadge"].Value);
        if (mark is { } known and not (BookingPaymentMark.None or BookingPaymentMark.AwaitingPayment))
            tags.Add(PaymentMark(known, localizer));
        return tags;
    }

    public static string PaymentMark(BookingPaymentMark mark, IStringLocalizer<PublicResource> localizer) => mark switch
    {
        BookingPaymentMark.Paid => localizer["Feed.PaymentPaid"].Value,
        BookingPaymentMark.AwaitingPayment => localizer["Feed.PaymentAwaiting"].Value,
        BookingPaymentMark.Membership => localizer["Feed.PaymentMembership"].Value,
        BookingPaymentMark.Refunded => localizer["Feed.PaymentRefunded"].Value,
        _ => string.Empty,
    };
}
