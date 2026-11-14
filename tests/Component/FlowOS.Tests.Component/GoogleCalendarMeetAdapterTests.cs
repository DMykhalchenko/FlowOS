// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Infrastructure.GoogleCalendar;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-406 (#10259) — the Meet request on a class's calendar event. Against a scripted handler, NOT the live API: whether the non-sensitive scope
// calendar.app.created lets an event in the app-created calendar carry conferenceData is not verified (Google's scope page is silent about it);
// these pin the request shape Google's guide describes and that a refusal keeps its status so the caller can fall back to a plain event.
public sealed class GoogleCalendarMeetAdapterTests
{
    private static readonly DateTimeOffset Start = new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero);
    private static readonly GoogleCalendarEventPayload Payload = new("Онлайн-йога", Start, Start.AddHours(1), null, null);

    [Fact]
    public async Task InsertWithMeet_PutsConferenceDataVersionInTheUrl_AndAsksForHangoutsMeet()
    {
        var handler = new Scripted((HttpStatusCode.OK, """{"id":"ev1","conferenceData":{"createRequest":{"status":{"statusCode":"success"}},"entryPoints":[{"entryPointType":"phone","uri":"tel:+1"},{"entryPointType":"video","uri":"https://meet.google.com/abc-defg-hij"}]}}"""));
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var result = await adapter.InsertEventWithMeetAsync("tok", "cal1", Payload, CancellationToken.None, tagAsFlowOsOwned: true);

        Assert.Equal(new GoogleCalendarInsertedEvent("ev1", "https://meet.google.com/abc-defg-hij"), result);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("POST", request.Method);
        Assert.Equal("https://www.googleapis.com/calendar/v3/calendars/cal1/events?conferenceDataVersion=1", request.Url);
        Assert.Equal("Bearer tok", request.Authorization);
        Assert.Contains("\"conferenceSolutionKey\":{\"type\":\"hangoutsMeet\"}", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"requestId\":\"", request.Body, StringComparison.Ordinal);
        Assert.Contains("\"source\":\"flowos\"", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InsertWithMeet_WhileGoogleIsStillCreatingTheConference_ReturnsTheEventWithNoLink()
    {
        var handler = new Scripted((HttpStatusCode.OK, """{"id":"ev2","conferenceData":{"createRequest":{"status":{"statusCode":"pending"}}}}"""));
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var result = await adapter.InsertEventWithMeetAsync("tok", "cal1", Payload, CancellationToken.None);

        Assert.Equal(new GoogleCalendarInsertedEvent("ev2", null), result);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task InsertWithMeet_WhenGoogleRefuses_KeepsTheStatus_SoTheCallerCanFallBack(HttpStatusCode status)
    {
        var adapter = new GoogleCalendarAdapter(new HttpClient(new Scripted((status, """{"error":"no"}"""))));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(() => adapter.InsertEventWithMeetAsync("tok", "cal1", Payload, CancellationToken.None));

        Assert.Equal((int)status, ex.StatusCode);
    }

    [Fact]
    public async Task AddMeetToEvent_PatchesTheExistingEvent_WithTheMeetRequest_AndReturnsTheLink()
    {
        var handler = new Scripted((HttpStatusCode.OK, """{"id":"ev1","conferenceData":{"createRequest":{"status":{"statusCode":"success"}},"entryPoints":[{"entryPointType":"video","uri":"https://meet.google.com/abc-defg-hij"}]}}"""));
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var url = await adapter.AddMeetToEventAsync("tok", "cal1", "ev1", CancellationToken.None);

        Assert.Equal("https://meet.google.com/abc-defg-hij", url);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("PATCH", request.Method);
        Assert.Equal("https://www.googleapis.com/calendar/v3/calendars/cal1/events/ev1?conferenceDataVersion=1", request.Url);
        Assert.Contains("\"conferenceSolutionKey\":{\"type\":\"hangoutsMeet\"}", request.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("\"summary\"", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddMeetToEvent_WhileGoogleIsStillCreating_ReturnsNull_AndARefusalKeepsItsStatus()
    {
        var pending = new GoogleCalendarAdapter(new HttpClient(new Scripted((HttpStatusCode.OK, """{"id":"ev1","conferenceData":{"createRequest":{"status":{"statusCode":"pending"}}}}"""))));
        Assert.Null(await pending.AddMeetToEventAsync("tok", "cal1", "ev1", CancellationToken.None));

        var refused = new GoogleCalendarAdapter(new HttpClient(new Scripted((HttpStatusCode.Forbidden, "{}"))));
        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(() => refused.AddMeetToEventAsync("tok", "cal1", "ev1", CancellationToken.None));
        Assert.Equal(403, ex.StatusCode);
    }

    // DEC-406 (#10259): a client-chosen event id makes the insert idempotent — the class's own push and the Meet flow can both insert under it and only one event exists.
    [Fact]
    public async Task Insert_UnderAChosenEventId_SendsItAsTheEventId()
    {
        var handler = new Scripted((HttpStatusCode.OK, """{"id":"0123456789abcdef0123456789abcdef"}"""));
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));
        var payload = new GoogleCalendarEventPayload("Онлайн-йога", Start, Start.AddHours(1), null, null, eventId: GoogleEventIds.ForSlot(Guid.Parse("01234567-89ab-cdef-0123-456789abcdef")));

        var id = await adapter.InsertEventAsync("tok", "cal1", payload, CancellationToken.None);

        Assert.Equal("0123456789abcdef0123456789abcdef", id);
        Assert.Contains("\"id\":\"0123456789abcdef0123456789abcdef\"", Assert.Single(handler.Requests).Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Insert_UnderAnEventIdThatAlreadyExists_409_ReturnsThatIdInsteadOfFailingOrDuplicating()
    {
        var adapter = new GoogleCalendarAdapter(new HttpClient(new Scripted((HttpStatusCode.Conflict, """{"error":{"code":409}}"""))));
        var payload = new GoogleCalendarEventPayload("Онлайн-йога", Start, Start.AddHours(1), null, null, eventId: "0123456789abcdef0123456789abcdef");

        Assert.Equal("0123456789abcdef0123456789abcdef", await adapter.InsertEventAsync("tok", "cal1", payload, CancellationToken.None));
    }

    [Fact]
    public async Task Insert_WithNoChosenId_409_IsStillAFailure()
    {
        var adapter = new GoogleCalendarAdapter(new HttpClient(new Scripted((HttpStatusCode.Conflict, "{}"))));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(() => adapter.InsertEventAsync("tok", "cal1", Payload, CancellationToken.None));
        Assert.Equal(409, ex.StatusCode);
    }

    [Fact]
    public void TheEventIdOfAClass_IsItsGuidInHex_WhichIsWithinGooglesBase32hexAlphabet()
    {
        var id = GoogleEventIds.ForSlot(Guid.NewGuid());

        Assert.Equal(32, id.Length);
        Assert.All(id, c => Assert.True(c is >= '0' and <= '9' or >= 'a' and <= 'v'));
    }

    [Fact]
    public async Task GetMeetUrl_ReadsOnlyTheConferenceField_AndReturnsTheVideoEntryPoint()
    {
        var handler = new Scripted((HttpStatusCode.OK, """{"id":"ev1","conferenceData":{"entryPoints":[{"entryPointType":"video","uri":"https://meet.google.com/abc-defg-hij"}]}}"""));
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var url = await adapter.GetMeetUrlAsync("tok", "cal1", "ev1", CancellationToken.None);

        Assert.Equal("https://meet.google.com/abc-defg-hij", url);
        Assert.Equal("https://www.googleapis.com/calendar/v3/calendars/cal1/events/ev1?fields=id%2CconferenceData", handler.Requests[0].Url);
    }

    [Fact]
    public async Task GetMeetUrl_ForAnEventWithNoConference_IsNull()
    {
        var adapter = new GoogleCalendarAdapter(new HttpClient(new Scripted((HttpStatusCode.OK, """{"id":"ev1"}"""))));

        Assert.Null(await adapter.GetMeetUrlAsync("tok", "cal1", "ev1", CancellationToken.None));
    }

    private sealed record Seen(string Method, string Url, string? Authorization, string Body);

    private sealed class Scripted : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses;

        public Scripted(params (HttpStatusCode Status, string Body)[] responses) => _responses = new Queue<(HttpStatusCode, string)>(responses);

        public List<Seen> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Seen(request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(), body));
            var (status, payload) = _responses.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(payload, Encoding.UTF8, "application/json") };
        }
    }
}
