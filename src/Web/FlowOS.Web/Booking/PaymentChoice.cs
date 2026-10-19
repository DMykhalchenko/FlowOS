// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>
/// #7408 (DEC-240/DEC-281) — the payment WAY a public guest picks for a class booking. Distinct from the
/// pay-TIMING choice (online / at-studio) the signed-in Ready step offers: the way gates the timing. It is
/// a Web-layer value, not a domain concept — it carries no persisted field and reconstructs from the
/// booking's own <c>IsTrial</c>/<c>MembershipId</c>. The register door (checkbox-ON) and the interactive
/// checkbox-OFF path map it onto <c>CreateBookingCommand</c>'s existing levers AFTER the OTP, re-checking
/// the chosen way against the now-resolved CRM client so a right lost since the sheet rendered never
/// silently charges (DEC-240 item 3).
/// </summary>
public enum PaymentChoice
{
    /// <summary>«Перше заняття · безкоштовно» — the first-class trial. Maps to <c>TrialRequested=true</c> only when
    /// <c>TrialEligibilityLookup</c> still grants the right post-OTP; a lost right reconciles to the full price
    /// («Разово») on the sheet before any confirmation, never a silent charge.</summary>
    FirstFree,

    /// <summary>«Разово» — pay per class: neither trial nor membership (<c>TrialRequested=false</c>, <c>MembershipId=null</c>).</summary>
    Single,

    /// <summary>«Абонемент» — drawn from a usable membership when one already exists; for a guest with none it is a
    /// selector that hands off to the studio's plans (<c>/s/{Slug}</c>) after sign-in, creating no class booking
    /// (owner, 2026-10-18). The purchase flow itself is out of #7408's scope.</summary>
    Membership,
}
