// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;

namespace FlowOS.Modules.Integrations.Infrastructure.GoogleCalendar;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — Google Calendar v3 REST implementation. No Google client
// SDK dependency: the surface used here (3 verbs, one resource) does not justify the dependency weight,
// matching this codebase's existing outbound-adapter convention (MonobankApiClient, LiqPay clients) of a
// plain typed HttpClient over the provider's REST API.
public sealed class GoogleCalendarAdapter : IGoogleCalendarAdapter
{
    private const string BaseUrl = "https://www.googleapis.com/calendar/v3";

    // The extendedProperties.private key/value the blueprint's Privacy invariants (Pattern B) names —
    // InsertEventAsync writes it, ListBusyBlocksAsync filters on it. Kept as one pair of constants so the
    // write and read sides cannot drift apart.
    private const string FlowOsTagKey = "source";
    private const string FlowOsTagValue = "flowos";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;

    public GoogleCalendarAdapter(HttpClient http) => _http = http;

    public async Task<string> InsertEventAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false)
    {
        using var request = BuildRequest(
            HttpMethod.Post, accessToken, $"/calendars/{Uri.EscapeDataString(calendarId)}/events", payload, tagAsFlowOsOwned);
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);

        // A client-chosen id that already exists is the same event made once before (409): the insert is idempotent under it, so the id is the answer (DEC-406, #10259).
        if (response.StatusCode == HttpStatusCode.Conflict && payload.EventId is { } existing)
            return existing;

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (result?.Id is null)
            throw new InvalidOperationException(DomainErrorCodes.Integration.GoogleCalendarRequestFailed);

        return result.Id;
    }

    // DEC-406 (#10259). conferenceDataVersion=1 must be in the URL: without it Google drops conferenceData and returns an event with no link and no error.
    public async Task<GoogleCalendarInsertedEvent> InsertEventWithMeetAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false)
    {
        var body = ToGoogleEvent(payload, tagAsFlowOsOwned) with
        {
            ConferenceData = new GoogleConferenceDataRequest(new GoogleCreateConferenceRequest(
                Guid.NewGuid().ToString("N"), new GoogleConferenceSolutionKey("hangoutsMeet"))),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/calendars/{Uri.EscapeDataString(calendarId)}/events?conferenceDataVersion=1")
        {
            Content = JsonContent.Create(body, options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (result?.Id is null)
            throw new InvalidOperationException(DomainErrorCodes.Integration.GoogleCalendarRequestFailed);

        return new GoogleCalendarInsertedEvent(result.Id, MeetUrlOf(result.ConferenceData));
    }

    public async Task<string?> AddMeetToEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
    {
        var body = new GoogleEventConferencePatch(new GoogleConferenceDataRequest(new GoogleCreateConferenceRequest(
            Guid.NewGuid().ToString("N"), new GoogleConferenceSolutionKey("hangoutsMeet"))));
        using var request = new HttpRequestMessage(
            HttpMethod.Patch,
            $"{BaseUrl}/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}?conferenceDataVersion=1")
        {
            Content = JsonContent.Create(body, options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        return MeetUrlOf(result?.ConferenceData);
    }

    public async Task<string?> GetMeetUrlAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"{BaseUrl}/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}?fields={Uri.EscapeDataString("id,conferenceData")}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        return MeetUrlOf(result?.ConferenceData);
    }

    // The link exists only once the conference is `success`; a `pending` or `failure` status, or no video entry point, is no link.
    private static string? MeetUrlOf(GoogleConferenceDataResponse? data)
        => data?.CreateRequest?.Status?.StatusCode is null or "success"
            ? data?.EntryPoints?.FirstOrDefault(e => e.EntryPointType == "video" && !string.IsNullOrWhiteSpace(e.Uri))?.Uri
            : null;

    public async Task UpdateEventAsync(
        string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken,
        bool tagAsFlowOsOwned = false)
    {
        // events.update is a full-resource PUT, not a patch — omitting extendedProperties here would
        // silently strip a source=flowos tag written by a prior InsertEventAsync(..., tagAsFlowOsOwned:
        // true), and ListBusyBlocksAsync would then report the practitioner's own synced session back to
        // them as a personal-calendar conflict. So the caller must restate the tag on every update.
        using var request = BuildRequest(
            HttpMethod.Put, accessToken,
            $"/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}", payload, tagAsFlowOsOwned);
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteEventAsync(string accessToken, string calendarId, string eventId, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Delete, $"{BaseUrl}/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);

        // 404 (never existed / already deleted) and 410 (Google's own "gone" status for a deleted
        // calendar event) both mean the desired end state already holds — not a failure to surface.
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            return;

        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<GoogleCalendarBusyBlock>> ListBusyBlocksAsync(
        string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken)
    {
        var timeMin = Uri.EscapeDataString(windowStartUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));
        var timeMax = Uri.EscapeDataString(windowEndUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture));

        var busyBlocks = new List<GoogleCalendarBusyBlock>();
        string? pageToken = null;

        // Google paginates events.list at 250 items/page by default — singleEvents=true expands every
        // recurring series into individual instances, so a wide window or a busy recurring schedule
        // routinely exceeds one page. Follow nextPageToken until Google stops returning one, or a busy
        // block past the first page would silently go undetected by Pattern B conflict detection.
        do
        {
            // singleEvents=true expands recurring events into individual instances — without it a
            // recurring block reports only its series start, which conflict detection would read as one
            // busy hour instead of every occurrence in the window. fields= restricts the wire payload to
            // exactly what this method is allowed to read past the adapter boundary: start/end, the tag
            // used to filter FlowOS's own writes out, and the pagination cursor — never
            // title/description/attendee/location.
            var path = $"/calendars/{Uri.EscapeDataString(calendarId)}/events" +
                $"?timeMin={timeMin}&timeMax={timeMax}&singleEvents=true&orderBy=startTime" +
                "&fields=" + Uri.EscapeDataString("nextPageToken,items(start,end,extendedProperties)") +
                (pageToken is null ? "" : $"&pageToken={Uri.EscapeDataString(pageToken)}");

            using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

            var result = await response.Content.ReadFromJsonAsync<GoogleEventsListResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);

            foreach (var item in result?.Items ?? [])
            {
                if (IsFlowOsTagged(item.ExtendedProperties))
                    continue;

                var start = ParseEventDateTime(item.Start);
                var end = ParseEventDateTime(item.End);
                if (start is null || end is null)
                    continue;

                busyBlocks.Add(new GoogleCalendarBusyBlock(start.Value, end.Value));
            }

            pageToken = result?.NextPageToken;
        }
        while (pageToken is not null);

        return busyBlocks;
    }

    public async Task PingAsync(string accessToken, string calendarId, CancellationToken cancellationToken)
    {
        // maxResults=1 + fields=items(id) — the cheapest request that still exercises the real
        // calendar.events scope and the real calendar, rather than a broader endpoint (calendars.get)
        // this token's scope cannot reach (see the interface doc comment).
        var path = $"/calendars/{Uri.EscapeDataString(calendarId)}/events?maxResults=1&fields=" + Uri.EscapeDataString("items(id)");

        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> CreateCalendarAsync(string accessToken, string summary, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/calendars")
        {
            Content = JsonContent.Create(new { summary }, options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (result?.Id is null)
            throw new InvalidOperationException(DomainErrorCodes.Integration.GoogleCalendarRequestFailed);

        return result.Id;
    }

    public async Task<IReadOnlyList<GoogleCalendarBusyBlock>> QueryFreeBusyAsync(
        string accessToken, string calendarId, DateTimeOffset windowStartUtc, DateTimeOffset windowEndUtc, CancellationToken cancellationToken)
    {
        var body = new
        {
            timeMin = windowStartUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            timeMax = windowEndUtc.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            items = new[] { new { id = calendarId } },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + "/freeBusy")
        {
            Content = JsonContent.Create(body, options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleFreeBusyResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        var busy = new List<GoogleCalendarBusyBlock>();
        if (result?.Calendars is { } calendars && calendars.TryGetValue(calendarId, out var calendar))
        {
            foreach (var range in calendar.Busy ?? [])
            {
                if (range.Start is null || range.End is null)
                    continue;

                busy.Add(new GoogleCalendarBusyBlock(
                    DateTimeOffset.Parse(range.Start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal),
                    DateTimeOffset.Parse(range.End, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)));
            }
        }

        return busy;
    }

    private static bool IsFlowOsTagged(GoogleExtendedPropertiesPayload? extendedProperties) =>
        extendedProperties?.Private is { } props
        && props.TryGetValue(FlowOsTagKey, out var value)
        && value == FlowOsTagValue;

    // A busy block can arrive timed ("dateTime") or as an all-day event ("date", no time component) —
    // Google's events.list uses one or the other per item, never both.
    private static DateTimeOffset? ParseEventDateTime(GoogleEventDateTime? value)
    {
        if (value?.DateTime is { } timed)
            return DateTimeOffset.Parse(timed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

        if (value?.Date is { } dateOnly)
            return new DateTimeOffset(DateOnly.Parse(dateOnly, CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        return null;
    }

    private static HttpRequestMessage BuildRequest(
        HttpMethod method, string accessToken, string path, GoogleCalendarEventPayload payload, bool tagAsFlowOsOwned)
    {
        var request = new HttpRequestMessage(method, BaseUrl + path)
        {
            Content = JsonContent.Create(ToGoogleEvent(payload, tagAsFlowOsOwned), options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    // The only mapping point where GoogleCalendarEventPayload's five fields become the provider's wire
    // shape — nothing added here can smuggle a field the payload record does not carry. ExtendedProperties
    // stays null (and so omitted from the wire, per SerializerOptions) unless the caller asked to tag —
    // Pattern A call sites never do, so their request body is byte-for-byte unchanged.
    private static GoogleEventRequest ToGoogleEvent(GoogleCalendarEventPayload payload, bool tagAsFlowOsOwned) => new(
        Id: payload.EventId,
        Summary: payload.Title,
        Location: payload.Location,
        Description: payload.PublicDescription,
        Start: new GoogleEventDateTime(payload.Start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)),
        End: new GoogleEventDateTime(payload.End.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)),
        ExtendedProperties: tagAsFlowOsOwned
            ? new GoogleExtendedPropertiesPayload(new Dictionary<string, string> { [FlowOsTagKey] = FlowOsTagValue })
            : null);

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new GoogleCalendarApiException((int)response.StatusCode, body);
    }

    private sealed record GoogleEventRequest(
        [property: JsonPropertyName("id")] string? Id,
        string Summary,
        string? Location,
        string? Description,
        GoogleEventDateTime Start,
        GoogleEventDateTime End,
        GoogleExtendedPropertiesPayload? ExtendedProperties = null,
        GoogleConferenceDataRequest? ConferenceData = null);

    private sealed record GoogleEventConferencePatch(GoogleConferenceDataRequest ConferenceData);

    private sealed record GoogleConferenceDataRequest(GoogleCreateConferenceRequest CreateRequest);

    private sealed record GoogleCreateConferenceRequest(string RequestId, GoogleConferenceSolutionKey ConferenceSolutionKey);

    private sealed record GoogleConferenceSolutionKey(string Type);

    private sealed record GoogleConferenceDataResponse(
        [property: JsonPropertyName("entryPoints")] List<GoogleEntryPoint>? EntryPoints,
        [property: JsonPropertyName("createRequest")] GoogleConferenceCreateResponse? CreateRequest);

    private sealed record GoogleEntryPoint(
        [property: JsonPropertyName("entryPointType")] string? EntryPointType,
        [property: JsonPropertyName("uri")] string? Uri);

    private sealed record GoogleConferenceCreateResponse(
        [property: JsonPropertyName("status")] GoogleConferenceStatus? Status);

    private sealed record GoogleConferenceStatus([property: JsonPropertyName("statusCode")] string? StatusCode);

    private sealed record GoogleEventDateTime(
        [property: JsonPropertyName("dateTime")] string? DateTime,
        [property: JsonPropertyName("date")] string? Date = null);

    private sealed record GoogleFreeBusyResponse(
        [property: JsonPropertyName("calendars")] Dictionary<string, GoogleFreeBusyCalendar>? Calendars);

    private sealed record GoogleFreeBusyCalendar(
        [property: JsonPropertyName("busy")] List<GoogleFreeBusyRange>? Busy);

    private sealed record GoogleFreeBusyRange(
        [property: JsonPropertyName("start")] string? Start,
        [property: JsonPropertyName("end")] string? End);

    private sealed record GoogleEventResponse(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("conferenceData")] GoogleConferenceDataResponse? ConferenceData = null);

    private sealed record GoogleExtendedPropertiesPayload(
        [property: JsonPropertyName("private")] Dictionary<string, string> Private);

    private sealed record GoogleEventsListResponse(
        [property: JsonPropertyName("items")] List<GoogleBusyBlockEvent>? Items,
        [property: JsonPropertyName("nextPageToken")] string? NextPageToken);

    // The response-side counterpart of GoogleEventRequest — deliberately narrower than the full Google
    // event resource. Only start/end/extendedProperties are asked for (via the request's fields=
    // parameter) and only those are modeled here, so there is no field this type could expose even if a
    // future caller tried to read one.
    private sealed record GoogleBusyBlockEvent(
        [property: JsonPropertyName("start")] GoogleEventDateTime? Start,
        [property: JsonPropertyName("end")] GoogleEventDateTime? End,
        [property: JsonPropertyName("extendedProperties")] GoogleExtendedPropertiesPayload? ExtendedProperties);
}
