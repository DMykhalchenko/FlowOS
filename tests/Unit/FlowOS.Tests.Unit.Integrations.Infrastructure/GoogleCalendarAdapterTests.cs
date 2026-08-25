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

    [Fact]
    public async Task InsertEventAsync_OnFailureStatus_ThrowsWithErrorCode()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""");
        var adapter = new GoogleCalendarAdapter(new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.InsertEventAsync("expired-token", "primary", ValidPayload(), CancellationToken.None));

        Assert.Contains("integration.google_calendar_request_failed", ex.Message);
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

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => adapter.DeleteEventAsync("access-token", "primary", "evt-123", CancellationToken.None));
    }
}
