// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Payments;

namespace FlowOS.Web.Leasing;

// Mirrors RentChargeStateFormatter next door — the feed row's own strings are plain text rather than
// IStringLocalizer lookups, matching that sibling's precedent (and DebtStateFormatter's before it)
// rather than introducing a second convention inside one module's surfaces.
internal static class HostLeaseStateFormatter
{
    public static string StatusLabel(HostLeaseDto lease, DateTimeOffset nowUtc) => lease.Status switch
    {
        "Proposed" => "Пропозиція",
        // Expiry is a READ, never a stored transition (DEC-098) — HostLeaseStatus has no Expired, and
        // this is the one place that computes it. An Active lease past its window is not "діє".
        "Active" when nowUtc >= lease.EffectiveToUtc => "Завершилась",
        "Active" => "Діє",
        "Declined" => "Відхилено",
        "Withdrawn" => "Відкликано",
        "Ended" => "Завершено",
        _ => lease.Status,
    };

    // Null HallId is the domain's "every hall the studio holds" (HostLease.AuthorisesAt); a hall that no
    // longer resolves reads the same way rather than as a GUID.
    public static string Scope(HostLeaseDto lease) =>
        string.IsNullOrWhiteSpace(lease.HallName) ? "вся студія" : lease.HallName;

    // Zero is a real term, not a missing value: DEC-098 says a zero rate means the venue hosts for free,
    // and «0.00 UAH» reads as a field nobody filled in.
    // #5803 — AdminMoneyDisplay, not Money.ToDisplay(): a lease rate has no public twin.
    public static string Rate(HostLeaseDto lease) =>
        lease.RateKopecks == 0 ? "безкоштовно" : AdminMoneyDisplay.Format(lease.RateKopecks);

    // EffectiveToUtc is EXCLUSIVE — HostLease.AuthorisesAt reads `now < EffectiveToUtc`, and the propose
    // form submits the start of the day AFTER the last one. So the raw value renders the wrong day: a
    // lease offered «до 30 вересня» read back «– 01.10.2026», one day longer than anyone agreed to.
    // Found live (#4646), not in review, and not visible in any unit test that round-trips the DTO.
    public static string Window(HostLeaseDto lease) =>
        $"{lease.EffectiveFromUtc.LocalDateTime:dd.MM.yyyy} – {lease.EffectiveToUtc.AddSeconds(-1).LocalDateTime:dd.MM.yyyy}";

    public static string GranteeFallback() => "Практик";

    public static string StudioFallback() => "Студія";
}
