// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// Where «Додати подію» goes: the event wizard, for a studio and for a teacher with no studio alike (#10828 layer 7f-3a; the wizard
// asks «Організатор» itself). The venue-less flat form stays only for «Створити сесію» until layer 7f-3b moves it to the wizard.
public static class EventCreateRoute
{
    public const string Studio = "/admin/schedule/new";
    public const string Venueless = "/practitioner/events/new";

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
