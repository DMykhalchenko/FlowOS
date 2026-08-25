// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — the outbound port to Google Calendar v3, per
// docs/architecture/integration-guidelines.md adapter-boundary rules: contract in Application,
// implementation in Infrastructure. The caller resolves and decrypts the ExternalAccount's access token
// (ICredentialEncryptionService) and passes it in per call — the adapter never holds or refreshes a
// credential itself, mirroring IMonobankApiClient's per-call token convention.
public interface IGoogleCalendarAdapter
{
    /// <summary>Creates an event on the given calendar. Returns the provider-assigned event id.</summary>
    Task<string> InsertEventAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken);

    Task UpdateEventAsync(
        string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes an event. Tolerates the event already being gone on the Google side (404/410) as success —
    /// the caller's own state is the source of truth for "should this event exist", not a second round-trip.
    /// </summary>
    Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken);
}
