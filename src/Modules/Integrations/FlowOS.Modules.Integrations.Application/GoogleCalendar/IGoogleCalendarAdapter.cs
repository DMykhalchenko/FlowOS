// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — the outbound port to Google Calendar v3, per
// docs/architecture/integration-guidelines.md adapter-boundary rules: contract in Application,
// implementation in Infrastructure. The caller resolves and decrypts the ExternalAccount's access token
// (ICredentialEncryptionService) and passes it in per call — the adapter never holds or refreshes a
// credential itself, mirroring IMonobankApiClient's per-call token convention.
// DEC-406 (#10259) — an event just created with a Google Meet request. `MeetUrl` is null while Google has not finished creating the
// conference (it is asynchronous: the response says `pending`) — read it later with GetMeetUrlAsync, never wait on it here.
public sealed record GoogleCalendarInsertedEvent(string EventId, string? MeetUrl);

public interface IGoogleCalendarAdapter
{
    /// <summary>
    /// DEC-406 (#10259) — creates an event AND asks Google for a Meet link on it (<c>conferenceData.createRequest</c>, hangoutsMeet).
    /// Whether the non-sensitive scope calendar.app.created allows this is NOT verified (Google's scope page is silent); a refusal
    /// surfaces as <see cref="GoogleCalendarApiException"/> with its status so the caller can fall back to a plain event.
    /// The default implementation inserts a plain event and reports no link, so an adapter that cannot ask for one stays correct.
    /// </summary>
    async Task<GoogleCalendarInsertedEvent> InsertEventWithMeetAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false)
        => new(await InsertEventAsync(accessToken, calendarId, payload, cancellationToken, tagAsFlowOsOwned).ConfigureAwait(false), null);

    /// <summary>
    /// DEC-406 (#10259) — asks Google for a Meet link on an event that ALREADY exists (<c>events.patch</c> with
    /// <c>conferenceData.createRequest</c>, <c>conferenceDataVersion=1</c> in the URL) and returns the link, or null while Google is still
    /// creating it. Measured 2026-11-14 on <c>calendar.app.created</c>: 200, status <c>success</c> at once. A refusal surfaces as
    /// <see cref="GoogleCalendarApiException"/>. The default implementation asks for nothing and reports no link.
    /// </summary>
    Task<string?> AddMeetToEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);

    /// <summary>
    /// DEC-406 (#10259) — the Meet link of an event, or null when the event has none or Google has not finished creating it.
    /// Reads only the conference field, never title, attendees or location.
    /// </summary>
    Task<string?> GetMeetUrlAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
        => Task.FromResult<string?>(null);

    /// <summary>
    /// Creates an event on the given calendar. Returns the provider-assigned event id.
    /// <paramref name="tagAsFlowOsOwned"/> stamps the event with the extendedProperties.private tag
    /// (source=flowos) that <see cref="ListBusyBlocksAsync"/> uses to exclude FlowOS's own writes from a
    /// Pattern B pull sync — additive and defaulted off, so Pattern A studio-calendar call sites (#4427)
    /// are unaffected.
    /// </summary>
    Task<string> InsertEventAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false);

    /// <summary>
    /// Updates an event. <paramref name="tagAsFlowOsOwned"/> must be restated on every update of a
    /// FlowOS-tagged event — events.update is a full-resource PUT, so omitting it strips the tag
    /// InsertEventAsync wrote (see <see cref="ListBusyBlocksAsync"/>).
    /// </summary>
    Task UpdateEventAsync(
        string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false);

    /// <summary>
    /// Deletes an event. Tolerates the event already being gone on the Google side (404/410) as success —
    /// the caller's own state is the source of truth for "should this event exist", not a second round-trip.
    /// </summary>
    Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken);

    /// <summary>
    /// Lists busy blocks (start/end only — never title/description/attendee/location) on the given
    /// calendar within the window, for Pattern B pull-sync conflict detection. Events tagged FlowOS-owned
    /// (see <see cref="InsertEventAsync"/>'s <c>tagAsFlowOsOwned</c>) are excluded here, at the adapter
    /// boundary, so a caller only ever sees genuine personal busy time.
    /// </summary>
    Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
        string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken);

    /// <summary>
    /// #3173 — the live health-probe call: proves the stored token still works against exactly the
    /// scope (calendar.events) it is actually used for, rather than a broader endpoint (e.g. calendars.get)
    /// that a calendar.events-only grant cannot reach and would misreport as unhealthy. Cheapest possible
    /// real request — a single-item events.list — not a dedicated read-only endpoint, because none exists
    /// within this scope. Throws (never returns a value) on any non-success response, same convention as
    /// every other method here.
    /// </summary>
    Task PingAsync(string accessToken, string calendarId, CancellationToken cancellationToken);

    /// <summary>
    /// G3 (#10257) — creates a secondary calendar owned by the app (scope calendar.app.created, non-sensitive)
    /// and returns its id. The person sees it by <paramref name="summary"/> next to their own calendars; FlowOS
    /// writes only there and never touches the primary one.
    /// </summary>
    Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken cancellationToken);

    /// <summary>
    /// G3 (#10257) — the free/busy answer for one calendar in a window (scope calendar.freebusy, non-sensitive):
    /// start/end only, by Google's own definition — no title, attendee or location can arrive. Used in place of
    /// <see cref="ListBusyBlocksAsync"/> for a connection that did not grant calendar.events.
    /// </summary>
    Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(
        string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken);
}
