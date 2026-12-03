// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// #3522 (TRC-GOOGLE-MAPS-005) — the "Get directions" destination, built in ONE place because two public
// surfaces render the affordance (the studio classes page and the booking page) and a studio must not be
// reachable at one address from one of them and another address from the other.
//
// A deep link, not the Directions API: google-integration-blueprint.md → Maps Platform Key Posture states
// the client-side directions link needs no API key at all, while Directions is server-side, IP-restricted
// and billed against a platform key that DEC-074 declined to buy. So the in-app-route option has no key to
// run on — the issue's open question is closed by that ruling, not by preference.
//
// This is a plain navigation target: no fetch, no iframe, no script, so it needs no CSP change and nothing
// leaves the browser until the user actually taps it.
public static class StudioDirections
{
    private const string DirectionsBase = "https://www.google.com/maps/dir/?api=1&destination=";

    // Null when the studio has no usable street address — the caller omits the affordance entirely rather
    // than rendering it disabled or pointed at an empty destination. A link that opens Maps at nothing is
    // worse than no link, because the user only finds out after leaving the page.
    //
    // The destination is the ADDRESS TEXT, not the coordinates Tenant now carries (#3532). Coordinates are
    // more precise; an address is more useful to arrive at, because Maps shows a named destination the
    // traveller can recognise instead of an unlabelled pin — and since #3529 the stored address is itself
    // a geocoder-canonical string picked from suggestions, so the precision gap is small. Revisit if a
    // studio is ever mis-routed, or once #3521 makes coordinates universal.
    public static string? BuildUrl(StudioNapProfile? nap) => BuildAddressUrl(Destination(nap));

    // The studio's address as one line («street, locality»), or null with no usable street. Locality is appended when present
    // but never required on its own: a street with no city still routes, a city with no street would send everyone to the city
    // centre. #12032: the calendar entry of a booked class carries the same line, so it and the route name one place.
    public static string? Destination(StudioNapProfile? nap)
    {
        if (nap?.StreetAddress is not { Length: > 0 } street || string.IsNullOrWhiteSpace(street))
            return null;

        return nap.AddressLocality is { Length: > 0 } locality && !string.IsNullOrWhiteSpace(locality)
            ? $"{street.Trim()}, {locality.Trim()}"
            : street.Trim();
    }

    // #12032 — where a booked class is, for a calendar entry (the booking page's Google link and its one-event .ics): «Online» for
    // an online class, else the studio's name and its address, else the name alone when the studio keeps no street address.
    public static string CalendarLocation(PublicSlotDetail slot, StudioNapProfile? nap) =>
        slot.Format == "Online" ? "Online"
        : Destination(nap) is { } address ? $"{slot.StudioName}, {address}"
        : slot.StudioName;

    // #6888 — the same deep link for a bare address string (a venue-less event's typed address), so the walk-in
    // card's «Адреса» link and a studio's route link are built by one rule.
    public static string? BuildAddressUrl(string? address) =>
        string.IsNullOrWhiteSpace(address) ? null : DirectionsBase + Uri.EscapeDataString(address.Trim());
}
