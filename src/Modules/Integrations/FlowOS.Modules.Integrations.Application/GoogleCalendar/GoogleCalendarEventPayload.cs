// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;

namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — the anti-corruption payload shape named by
// docs/architecture/integration-guidelines.md's adapter-boundary rules. This is a hard data-minimization
// boundary: the ONLY fields a calendar-sync consumer may carry across it. Booking, student identity, and
// payment data must never reach Google's API regardless of what the source ScheduleCreated/Updated event
// carries — a caller cannot pass what this record has no field for.
public sealed record GoogleCalendarEventPayload
{
    public string Title { get; }
    public DateTimeOffset Start { get; }
    public DateTimeOffset End { get; }
    public string? Location { get; }
    public string? PublicDescription { get; }

    // DEC-406 (#10259) — a client-chosen Google event id (see GoogleEventIds). Calendar refuses a second insert under the same id with 409, which is what stops a class from getting two events.
    public string? EventId { get; }

    public GoogleCalendarEventPayload(string title, DateTimeOffset start, DateTimeOffset end, string? location, string? publicDescription, string? eventId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        if (end <= start)
            throw new InvalidOperationException(DomainErrorCodes.Integration.GoogleCalendarEventInvalidRange);

        Title = title;
        Start = start;
        End = end;
        Location = location;
        PublicDescription = publicDescription;
        EventId = eventId;
    }
}
