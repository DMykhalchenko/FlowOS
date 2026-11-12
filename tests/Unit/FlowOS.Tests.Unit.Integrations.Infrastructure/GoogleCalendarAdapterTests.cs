// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Infrastructure.GoogleCalendar;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — against a faked HTTP transport, not a live Google call,
// matching the DoD bullet and this repo's existing HttpMessageHandler-fake convention (never Moq).
public sealed class GoogleCalendarAdapterTests
{
    private static GoogleCalendarEventPayload ValidPayload() => new(
        title: "Morning Vinyasa",
        start: new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero),
        end: new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero),
        location: "Studio A",
        publicDescription: "A gentle morning flow");

    [Fact]
    public async Task InsertEventAsync_OnSuccess_ReturnsProviderEventId()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"id":"evt-123"}""");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var eventId = await adapter.InsertEventAsync("access-token", "primary", ValidPayload(), CancellationToken.None);

        Assert.Equal("evt-123", eventId);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("Bearer", sent.Headers.Authorization?.Scheme);
        Assert.Equal("access-token", sent.Headers.Authorization?.Parameter);
        Assert.EndsWith("/calendars/primary/events", sent.RequestUri!.ToString());
    }

    [Fact]
    public async Task InsertEventAsync_OnlyCarriesTheFiveAllowedFields()
    {
        // The adapter disposes its HttpRequestMessage (and content) as soon as SendAsync returns, so the
        // body must be captured INSIDE the handler callback — reading handler.Requests[0].Content
        // afterward throws ObjectDisposedException.
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"evt-123"}""") };
        });
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.InsertEventAsync("access-token", "primary", ValidPayload(), CancellationToken.None);

        using var json = JsonDocument.Parse(capturedBody!);
        var propertyNames = json.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();

        // The data-minimization boundary, verified at the wire level: only these keys may ever leave the
        // process toward Google, whatever the caller resolved a Hall/session/booking to contain.
        Assert.Equal(new HashSet<string> { "summary", "location", "description", "start", "end" }, propertyNames);
    }

    [Fact]
    public async Task UpdateEventAsync_SendsPutToTheEventResource()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, "{}");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.UpdateEventAsync("access-token", "primary", "evt-123", ValidPayload(), CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Put, sent.Method);
        Assert.EndsWith("/calendars/primary/events/evt-123", sent.RequestUri!.ToString());
    }

    // #4570 — the status is a FIELD now, not a substring of the message. A caller that wants to answer a
    // 401 differently from a 500 (the blueprint's "attempt silent refresh" row) had no way to ask before
    // this except by parsing another module's error text.
    [Fact]
    public async Task InsertEventAsync_OnFailureStatus_ThrowsWithTheProviderStatus()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(
            () => adapter.InsertEventAsync("expired-token", "primary", ValidPayload(), CancellationToken.None));

        Assert.Equal(401, ex.StatusCode);
        Assert.True(ex.IsUnauthorized);

        // Still an InvalidOperationException, which is what leaves every existing catch site — both
        // Pattern A tenant-calendar handlers and the practitioner paths — behaving exactly as before.
        Assert.IsAssignableFrom<InvalidOperationException>(ex);
        Assert.Contains("integration.google_calendar_request_failed", ex.Message);
    }

    // The control for the test above: a non-401 refusal carries its own status and is NOT unauthorized,
    // so "IsUnauthorized" is answering the status rather than answering "did anything fail".
    [Fact]
    public async Task ListBusyBlocksAsync_OnServerError_ThrowsWithThatStatus_NotUnauthorized()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "boom");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(
            () => adapter.ListBusyBlocksAsync(
                "access-token", "primary", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), CancellationToken.None));

        Assert.Equal(500, ex.StatusCode);
        Assert.False(ex.IsUnauthorized);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Gone)]
    public async Task DeleteEventAsync_ToleratesEventAlreadyGone(HttpStatusCode status)
    {
        var handler = StubHttpMessageHandler.Returning(status, "");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        // Must not throw.
        await adapter.DeleteEventAsync("access-token", "primary", "evt-already-gone", CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Delete, sent.Method);
    }

    [Fact]
    public async Task DeleteEventAsync_OnSuccess_DoesNotThrow()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.NoContent, "");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.DeleteEventAsync("access-token", "primary", "evt-123", CancellationToken.None);
    }

    [Fact]
    public async Task DeleteEventAsync_OnOtherFailure_Throws()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.InternalServerError, "boom");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await Assert.ThrowsAsync<GoogleCalendarApiException>(
            () => adapter.DeleteEventAsync("access-token", "primary", "evt-123", CancellationToken.None));
    }

    [Fact]
    public async Task InsertEventAsync_WhenTaggedFlowOsOwned_AddsExtendedPropertiesPrivateSource()
    {
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"evt-123"}""") };
        });
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.InsertEventAsync("access-token", "primary", ValidPayload(), CancellationToken.None, tagAsFlowOsOwned: true);

        using var json = JsonDocument.Parse(capturedBody!);
        var tag = json.RootElement.GetProperty("extendedProperties").GetProperty("private").GetProperty("source").GetString();
        Assert.Equal("flowos", tag);
    }

    [Fact]
    public async Task InsertEventAsync_WhenNotTagged_OmitsExtendedProperties()
    {
        // Regression guard for the DoD's "Pattern A call sites compile and behave unchanged" bullet:
        // the untagged wire body must still carry exactly the five original keys.
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"id":"evt-123"}""") };
        });
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.InsertEventAsync("access-token", "primary", ValidPayload(), CancellationToken.None);

        using var json = JsonDocument.Parse(capturedBody!);
        var propertyNames = json.RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { "summary", "location", "description", "start", "end" }, propertyNames);
    }

    [Fact]
    public async Task ListBusyBlocksAsync_ReturnsOnlyStartEndForUntaggedEvents()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """
            {
              "items": [
                { "start": { "dateTime": "2026-09-01T08:00:00Z" }, "end": { "dateTime": "2026-09-01T09:00:00Z" } },
                { "start": { "dateTime": "2026-09-02T10:00:00Z" }, "end": { "dateTime": "2026-09-02T11:00:00Z" },
                  "extendedProperties": { "private": { "source": "flowos" } } }
              ]
            }
            """);
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var busyBlocks = await adapter.ListBusyBlocksAsync(
            "access-token", "primary",
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        // The FlowOS-tagged event is excluded — the caller (pull sync, task 4) only ever sees genuine
        // personal busy time.
        var block = Assert.Single(busyBlocks);
        Assert.Equal(new DateTimeOffset(2026, 9, 1, 8, 0, 0, TimeSpan.Zero), block.Start);
        Assert.Equal(new DateTimeOffset(2026, 9, 1, 9, 0, 0, TimeSpan.Zero), block.End);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.EndsWith("/calendars/primary/events", sent.RequestUri!.GetLeftPart(UriPartial.Path));
    }

    [Fact]
    public async Task ListBusyBlocksAsync_ExcludesFlowOsTaggedEvents()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """
            {
              "items": [
                { "start": { "dateTime": "2026-09-01T08:00:00Z" }, "end": { "dateTime": "2026-09-01T09:00:00Z" },
                  "extendedProperties": { "private": { "source": "flowos" } } }
              ]
            }
            """);
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var busyBlocks = await adapter.ListBusyBlocksAsync(
            "access-token", "primary",
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Empty(busyBlocks);
    }

    [Fact]
    public async Task ListBusyBlocksAsync_HandlesAllDayEvents()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """
            { "items": [ { "start": { "date": "2026-09-01" }, "end": { "date": "2026-09-02" } } ] }
            """);
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var busyBlocks = await adapter.ListBusyBlocksAsync(
            "access-token", "primary",
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        var block = Assert.Single(busyBlocks);
        Assert.Equal(new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero), block.Start);
        Assert.Equal(new DateTimeOffset(2026, 9, 2, 0, 0, 0, TimeSpan.Zero), block.End);
    }

    [Fact]
    public async Task UpdateEventAsync_WhenTaggedFlowOsOwned_RestatesExtendedPropertiesPrivateSource()
    {
        // events.update is a full-resource PUT — omitting the tag on update would silently strip it from
        // Google's copy of a previously FlowOS-tagged event.
        string? capturedBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            capturedBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") };
        });
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.UpdateEventAsync("access-token", "primary", "evt-123", ValidPayload(), CancellationToken.None, tagAsFlowOsOwned: true);

        using var json = JsonDocument.Parse(capturedBody!);
        var tag = json.RootElement.GetProperty("extendedProperties").GetProperty("private").GetProperty("source").GetString();
        Assert.Equal("flowos", tag);
    }

    [Fact]
    public async Task ListBusyBlocksAsync_FollowsNextPageTokenAcrossMultiplePages()
    {
        var pageTokensSeen = new List<string?>();
        var handler = new StubHttpMessageHandler(request =>
        {
            var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
            pageTokensSeen.Add(query["pageToken"]);

            var body = query["pageToken"] is null
                ? """{ "items": [ { "start": { "dateTime": "2026-09-01T08:00:00Z" }, "end": { "dateTime": "2026-09-01T09:00:00Z" } } ], "nextPageToken": "page-2" }"""
                : """{ "items": [ { "start": { "dateTime": "2026-09-02T08:00:00Z" }, "end": { "dateTime": "2026-09-02T09:00:00Z" } } ] }""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) };
        });
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var busyBlocks = await adapter.ListBusyBlocksAsync(
            "access-token", "primary",
            new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 9, 3, 0, 0, 0, TimeSpan.Zero),
            CancellationToken.None);

        Assert.Equal(2, busyBlocks.Count);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal([null, "page-2"], pageTokensSeen);
    }

    [Fact]
    public void GoogleCalendarBusyBlock_OnlyExposesStartAndEnd()
    {
        // Adapter-boundary privacy assertion (DoD bullet): no title/description/attendee/location field
        // exists on the type ListBusyBlocksAsync returns, so a caller cannot read one even by accident.
        var properties = typeof(GoogleCalendarBusyBlock).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.Equal(new HashSet<string> { "Start", "End" }, properties);
    }

    // #3173 — the live health-probe call.
    [Fact]
    public async Task PingAsync_OnSuccess_DoesNotThrow_AndHitsEventsListWithMaxResultsOne()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"items":[]}""");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        await adapter.PingAsync("access-token", "primary", CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Contains("/calendars/primary/events", sent.RequestUri!.ToString());
        Assert.Contains("maxResults=1", sent.RequestUri!.ToString());
        Assert.Equal("Bearer", sent.Headers.Authorization?.Scheme);
        Assert.Equal("access-token", sent.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task PingAsync_OnUnauthorized_ThrowsWithIsUnauthorizedTrue()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, "token expired");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(() =>
            adapter.PingAsync("expired-token", "primary", CancellationToken.None));

        Assert.True(ex.IsUnauthorized);
    }

    // G3 (#10257) — the secondary calendar the non-sensitive scope allows.
    [Fact]
    public async Task CreateCalendarAsync_PostsTheSummary_AndReturnsTheCalendarId()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"id":"abc@group.calendar.google.com"}""");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var id = await adapter.CreateCalendarAsync("access-token", "FlowOS", CancellationToken.None);

        Assert.Equal("abc@group.calendar.google.com", id);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.EndsWith("/calendars", sent.RequestUri!.AbsolutePath);
        Assert.Equal("access-token", sent.Headers.Authorization?.Parameter);
    }

    [Fact]
    public async Task QueryFreeBusyAsync_ReturnsTheBusyRanges_OfTheAskedCalendarOnly()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """
            {"calendars":{"primary":{"busy":[{"start":"2026-11-20T09:00:00Z","end":"2026-11-20T10:00:00Z"}]},"other":{"busy":[{"start":"2026-11-21T09:00:00Z","end":"2026-11-21T10:00:00Z"}]}}}
            """);
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var blocks = await adapter.QueryFreeBusyAsync(
            "access-token", "primary", DateTimeOffset.Parse("2026-11-20T00:00:00Z"), DateTimeOffset.Parse("2026-12-20T00:00:00Z"), CancellationToken.None);

        var block = Assert.Single(blocks);
        Assert.Equal(DateTimeOffset.Parse("2026-11-20T09:00:00Z"), block.Start);
        Assert.Equal(DateTimeOffset.Parse("2026-11-20T10:00:00Z"), block.End);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.EndsWith("/freeBusy", sent.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task QueryFreeBusyAsync_OnUnauthorized_ThrowsWithIsUnauthorizedTrue()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, "token expired");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<GoogleCalendarApiException>(() =>
            adapter.QueryFreeBusyAsync("expired-token", "primary", DateTimeOffset.Parse("2026-11-20T00:00:00Z"), DateTimeOffset.Parse("2026-11-21T00:00:00Z"), CancellationToken.None));

        Assert.True(ex.IsUnauthorized);
    }
}
