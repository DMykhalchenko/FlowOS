// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// Where «Додати подію» goes: the event wizard, for a studio and for a teacher with no studio alike (#10828 layer 7f-3a; the wizard
// asks «Організатор» itself). Since layer 7f-3b «Створити заняття» on a session request opens it too, and the venue-less flat form is gone.
public static class EventCreateRoute
{
    public const string Studio = DockPageActionTargets.NewClass;

    // #6769, moved to the wizard by #10828 layer 7f-3b (board EventWhoRequest) — «Створити заняття» on an acknowledged session request: the wizard as her own
    // class, prefilled with the requested moment on the STUDIO's clock (?date&time, #3750), the requested format and discipline, and — for an individual
    // session only — the student, booked on «Опублікувати». `interest` lets the wizard link the class it publishes back to the request.
    public static string ForSessionInterest(
        Guid requestId, DateTimeOffset? requestedStartUtc, SessionFormat format, PlatformActorId student, StudioTime studioTime, string? discipline = null)
    {
        // A request without a date (D52-X63l) prefills none: the teacher picks the day and time in the form.
        var moment = requestedStartUtc is { } start ? studioTime.ToDisplay(start) : (DateTimeOffset?)null;
        var query = (moment is { } local
                ? $"date={local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}&time={local.ToString("HH:mm", CultureInfo.InvariantCulture)}&"
                : string.Empty)
            + (format == SessionFormat.Individual
                ? $"format=individual&student={student.Value}"
                : "format=group")
            + (string.IsNullOrWhiteSpace(discipline) ? string.Empty : $"&discipline={Uri.EscapeDataString(discipline)}")
            + $"&interest={requestId}";
        return $"{Studio}?{query}";
    }

    // D52-X63z (#12806) — «Створити заняття» on a request that names a space: the wizard with what the request asks for. Nobody is booked and nothing is linked:
    // the person is told when a matching class is published (D52-X63q).
    public static string ForSpaceRequest(SeekWhen when, SessionFormat format, string? discipline, StudioTime studioTime)
    {
        var days = string.Join(",", SeekFormState.Week.Where(d => when.Days.HasFlag(d)).Select(d => d.ToString()[..3].ToLowerInvariant()));
        var query = $"format={(format == SessionFormat.Individual ? "individual" : "group")}"
            + (days.Length > 0 ? $"&days={days}" : string.Empty)
            + (when.Time is { } time ? $"&from={time.ToString("HH:mm", CultureInfo.InvariantCulture)}" : string.Empty)
            + (string.IsNullOrWhiteSpace(discipline) ? string.Empty : $"&discipline={Uri.EscapeDataString(discipline)}");
        return $"{Studio}?{query}";
    }
}
