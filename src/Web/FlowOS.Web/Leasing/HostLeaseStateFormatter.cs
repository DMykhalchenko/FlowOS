// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Leasing;

// Mirrors RentChargeStateFormatter next door: resolved through AdminText (#5892), the one convention these
// record-called formatters share.
internal static class HostLeaseStateFormatter
{
    public static string StatusLabel(HostLeaseDto lease, DateTimeOffset nowUtc) => lease.Status switch
    {
        "Proposed" => AdminText.Get("State.HostLease.Proposed"),
        // Expiry is a READ, never a stored transition (DEC-098) — HostLeaseStatus has no Expired, and
        // this is the one place that computes it. An Active lease past its window is not "діє", and it reads
        // «Строк минув» rather than «Завершилась», which was one letter-form from «Завершено» (Ended by a person).
        "Active" when nowUtc >= lease.EffectiveToUtc => AdminText.Get("State.HostLease.Expired"),
        "Active" => AdminText.Get("State.HostLease.Active"),
        "Declined" => AdminText.Get("State.HostLease.Declined"),
        "Withdrawn" => AdminText.Get("State.HostLease.Withdrawn"),
        "Ended" => AdminText.Get("State.HostLease.Ended"),
        _ => lease.Status,
    };

    // Null HallId is the domain's "every hall the studio holds" (HostLease.AuthorisesAt); a hall that no
    // longer resolves reads the same way rather than as a GUID.
    public static string Scope(HostLeaseDto lease) =>
        string.IsNullOrWhiteSpace(lease.HallName) ? AdminText.Get("State.HostLease.WholeVenue") : lease.HallName;

    // Zero is a real term, not a missing value: DEC-098 says a zero rate means the venue hosts for free,
    // and «0.00 UAH» reads as a field nobody filled in.
    // #5803 — AdminMoneyDisplay, not Money.ToDisplay(): a lease rate has no public twin.
    public static string Rate(HostLeaseDto lease) =>
        lease.RateKopecks == 0 ? AdminText.Get("State.HostLease.Free") : AdminMoneyDisplay.Format(lease.RateKopecks);

    // EffectiveToUtc is EXCLUSIVE — HostLease.AuthorisesAt reads `now < EffectiveToUtc`, and the propose
    // form submits the start of the day AFTER the last one. So the raw value renders the wrong day: a
    // lease offered «до 30 вересня» read back «– 01.10.2026», one day longer than anyone agreed to.
    // Found live (#4646), not in review, and not visible in any unit test that round-trips the DTO.
    public static string Window(HostLeaseDto lease) =>
        $"{lease.EffectiveFromUtc.LocalDateTime:dd.MM.yyyy} – {lease.EffectiveToUtc.AddSeconds(-1).LocalDateTime:dd.MM.yyyy}";

    // #6315 — the same window on the STUDIO's clock. `.LocalDateTime` above is the host process's zone,
    // UTC on every deployed container, so a window stored as Kyiv midnight (21:00Z the day before) reads
    // one day early — the defect HostLeaseProposedNotificationHandler already names and avoids. #6327
    // moves the feed rows (HostLeaseFeedItem/LeasedHallFeedItem) onto this same overload.
    public static string Window(HostLeaseDto lease, StudioTime studioTime) =>
        $"{Day(lease.EffectiveFromUtc, studioTime)} – {LastDay(lease, studioTime)}";

    // #9033 — the feed row's window as the boards write it: «до 31 грудня», the year only when it is not the current one. Both days are read on the
    // STUDIO's clock; `nowUtc` is the row's own, never the process clock.
    public static string Until(HostLeaseDto lease, StudioTime studioTime, DateTimeOffset nowUtc)
    {
        var last = studioTime.ToDisplay(lease.EffectiveToUtc.AddSeconds(-1));
        var format = last.Year == studioTime.ToDisplay(nowUtc).Year ? "d MMMM" : "d MMMM yyyy";
        return string.Format(CultureInfo.CurrentCulture, AdminText.Get("State.HostLease.Until"), last.ToString(format, CultureInfo.CurrentCulture));
    }

    // The window's last day. EffectiveToUtc is exclusive, so the last live second is one before it.
    public static string LastDay(HostLeaseDto lease, StudioTime studioTime) =>
        Day(lease.EffectiveToUtc.AddSeconds(-1), studioTime);

    public static string Day(DateTimeOffset utc, StudioTime studioTime) =>
        studioTime.ToDisplay(utc).ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);

    // #6315 — the rate WITH its unit. The model has exactly one: a charge per class created under the
    // grant (RentChargeOnScheduleCreatedHandler, DEC-094 rule 5), so the unit is a fact, not a field.
    public static string RateWithUnit(HostLeaseDto lease) =>
        lease.RateKopecks == 0
            ? AdminText.Get("State.HostLease.Free")
            : string.Format(CultureInfo.CurrentCulture, AdminText.Get("HostLease.RatePerClass"), AdminMoneyDisplay.Format(lease.RateKopecks));

    public static string GranteeFallback() => AdminText.Get("State.PractitionerFallback");

    public static string StudioFallback() => AdminText.Get("State.StudioFallback");
}
