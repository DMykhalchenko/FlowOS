// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Feed;

// Where «Додати подію» goes. /admin/schedule/new resolves the tenant from the caller's claims and refuses
// an account that has none, so a practitioner with no studio of their own needs the venue-less form
// (/practitioner/events/new, #6479) — which used to be reachable only from an EMPTY cell's assist card (#6551).
public static class EventCreateRoute
{
    public const string Studio = "/admin/schedule/new";
    public const string Venueless = "/practitioner/events/new";

    public static string Href(bool hasTenant) => hasTenant ? Studio : Venueless;

    // #6615 — the other create form, for the in-form «У студії / Без студії» switch. Only `?date=` travels;
    // anything longer (a description) would belong in a holder, not a URL.
    public static string Sibling(bool toStudio, string? date)
    {
        var route = toStudio ? Studio : Venueless;
        return string.IsNullOrWhiteSpace(date) ? route : $"{route}?date={Uri.EscapeDataString(date)}";
    }
}
