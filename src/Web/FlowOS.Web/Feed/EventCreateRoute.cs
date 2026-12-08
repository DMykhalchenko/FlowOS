// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// Where «Додати подію» goes. /admin/schedule/new resolves the tenant from the caller's claims and refuses
// an account that has none, so a practitioner with no studio of their own needs the venue-less form
// (/practitioner/events/new, #6479) — which used to be reachable only from an EMPTY cell's assist card (#6551).
public static class EventCreateRoute
{
    public const string Studio = "/admin/schedule/new";
    public const string Venueless = "/practitioner/events/new";

    public static string Href(bool hasTenant) => hasTenant ? Studio : Venueless;

    // #6615 — the other create form, for the in-form «Організатор» control. Only `?date=` travels;
    // anything longer (a description) would belong in a holder, not a URL.
    public static string Sibling(bool toStudio, string? date)
    {
        var route = toStudio ? Studio : Venueless;
        return string.IsNullOrWhiteSpace(date) ? route : $"{route}?date={Uri.EscapeDataString(date)}";
    }

    // #6769 — «Створити сесію» on an acknowledged session-interest request: the venue-less form, prefilled with the
    // requested moment on the STUDIO's clock (the form reads wall-clock, #3750), the requested format, and — for an
    // individual session only — the student. `type=class` is explicit for a group request because a bare `student`
    // implies an individual session. `interest` lets the form link the slot it saves back to the request.
    public static string ForSessionInterest(
        Guid requestId, DateTimeOffset? requestedStartUtc, SessionFormat format, PlatformActorId student, StudioTime studioTime, string? discipline = null)
    {
        // A request without a date (D52-X63l) prefills none: the teacher picks the day and time in the form.
        var moment = requestedStartUtc is { } start ? studioTime.ToDisplay(start) : (DateTimeOffset?)null;
        var query = (moment is { } local
                ? $"date={local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}&time={local.ToString("HH:mm", CultureInfo.InvariantCulture)}&"
                : string.Empty)
            + (format == SessionFormat.Individual
                ? $"type=individual&student={student.Value}"
                : "type=class")
            + (string.IsNullOrWhiteSpace(discipline) ? string.Empty : $"&discipline={Uri.EscapeDataString(discipline)}")
            + $"&interest={requestId}";
        return $"{Venueless}?{query}";
    }
}
