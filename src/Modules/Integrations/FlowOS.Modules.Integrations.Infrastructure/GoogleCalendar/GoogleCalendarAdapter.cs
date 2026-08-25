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

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly HttpClient _http;

    public GoogleCalendarAdapter(HttpClient http) => _http = http;

    public async Task<string> InsertEventAsync(
        string accessToken, string calendarId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken)
    {
        using var request = BuildRequest(HttpMethod.Post, accessToken, $"/calendars/{Uri.EscapeDataString(calendarId)}/events", payload);
        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        await EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);

        var result = await response.Content.ReadFromJsonAsync<GoogleEventResponse>(SerializerOptions, cancellationToken).ConfigureAwait(false);
        if (result?.Id is null)
            throw new InvalidOperationException(DomainErrorCodes.Integration.GoogleCalendarRequestFailed);

        return result.Id;
    }

    public async Task UpdateEventAsync(
        string accessToken, string calendarId, string eventId, GoogleCalendarEventPayload payload, CancellationToken cancellationToken)
    {
        using var request = BuildRequest(
            HttpMethod.Put, accessToken,
            $"/calendars/{Uri.EscapeDataString(calendarId)}/events/{Uri.EscapeDataString(eventId)}", payload);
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

    private static HttpRequestMessage BuildRequest(HttpMethod method, string accessToken, string path, GoogleCalendarEventPayload payload)
    {
        var request = new HttpRequestMessage(method, BaseUrl + path)
        {
            Content = JsonContent.Create(ToGoogleEvent(payload), options: SerializerOptions),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    // The only mapping point where GoogleCalendarEventPayload's five fields become the provider's wire
    // shape — nothing added here can smuggle a field the payload record does not carry.
    private static GoogleEventRequest ToGoogleEvent(GoogleCalendarEventPayload payload) => new(
        Summary: payload.Title,
        Location: payload.Location,
        Description: payload.PublicDescription,
        Start: new GoogleEventDateTime(payload.Start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)),
        End: new GoogleEventDateTime(payload.End.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)));

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
            return;

        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        throw new InvalidOperationException($"{DomainErrorCodes.Integration.GoogleCalendarRequestFailed}: {(int)response.StatusCode} {body}");
    }

    private sealed record GoogleEventRequest(
        string Summary,
        string? Location,
        string? Description,
        GoogleEventDateTime Start,
        GoogleEventDateTime End);

    private sealed record GoogleEventDateTime(
        [property: JsonPropertyName("dateTime")] string DateTime);

    private sealed record GoogleEventResponse(
        [property: JsonPropertyName("id")] string? Id);
}
