// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Zoom;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure.Zoom;

// Against a faked HTTP transport, never a live Zoom call (GoogleOAuthClientTests' convention).
public sealed class ZoomApiClientTests
{
    private static ZoomApiClient Build(StubHttpMessageHandler handler)
        => new(new HttpClient(handler), Options.Create(new ZoomOptions { ClientId = "cid", ClientSecret = "secret" }));

    private static StubHttpMessageHandler Json(HttpStatusCode status, object body)
        => StubHttpMessageHandler.Returning(status, JsonSerializer.Serialize(body));

    // Reads the body NOW — the request is disposed by the client once the call returns.
    private static (StubHttpMessageHandler Handler, List<string> Bodies) Capturing(HttpStatusCode status, object responseBody)
    {
        var bodies = new List<string>();
        var handler = new StubHttpMessageHandler(request =>
        {
            bodies.Add(request.Content is null ? string.Empty : request.Content.ReadAsStringAsync().GetAwaiter().GetResult());
            return new HttpResponseMessage(status) { Content = new StringContent(JsonSerializer.Serialize(responseBody)) };
        });
        return (handler, bodies);
    }

    [Fact]
    public async Task ExchangeCode_SendsBasicAuthAndTheCode_AndReadsTheTokens()
    {
        var (handler, bodies) = Capturing(HttpStatusCode.OK, new { access_token = "a", refresh_token = "r", expires_in = 3599 });
        var client = Build(handler);

        var tokens = await client.ExchangeCodeAsync("the-code", "https://app.example/connect/practitioner-zoom/callback", CancellationToken.None);

        Assert.Equal(new ZoomTokens("a", "r", 3599), tokens);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("https://zoom.us/oauth/token", sent.RequestUri!.ToString());
        Assert.Equal("Basic", sent.Headers.Authorization!.Scheme);
        Assert.Equal("cid:secret", Encoding.UTF8.GetString(Convert.FromBase64String(sent.Headers.Authorization.Parameter!)));
        Assert.Contains("grant_type=authorization_code", bodies.Single(), StringComparison.Ordinal);
        Assert.Contains("code=the-code", bodies.Single(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Refresh_WithARefusedGrant_IsUnauthorized(HttpStatusCode status)
    {
        var client = Build(Json(status, new { reason = "Invalid authorization code", error = "invalid_grant" }));

        var ex = await Assert.ThrowsAsync<ZoomApiException>(() => client.RefreshAsync("old", CancellationToken.None));

        Assert.Equal(ZoomApiFailure.Unauthorized, ex.Failure);
    }

    [Fact]
    public async Task GetAccount_ReadsTheIdAndThePlanType_WithABearerToken()
    {
        var handler = Json(HttpStatusCode.OK, new { id = "u1", type = 2, email = "someone@example.com" });

        var account = await Build(handler).GetAccountAsync("tok", CancellationToken.None);

        Assert.Equal(new ZoomAccount("u1", 2), account);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal("https://api.zoom.us/v2/users/me", sent.RequestUri!.ToString());
        Assert.Equal("Bearer", sent.Headers.Authorization!.Scheme);
        Assert.Equal("tok", sent.Headers.Authorization.Parameter);
    }

    [Fact]
    public async Task CreateMeeting_PostsAScheduledMeetingInUtc_WithTheAgendaAndNoRegistration()
    {
        var (handler, bodies) = Capturing(HttpStatusCode.Created, new { id = 8123456789L, join_url = "https://example.com/j/8123456789", start_url = "https://example.com/s/secret" });

        var meeting = await Build(handler).CreateMeetingAsync(
            "tok", new ZoomMeetingSpec("Morning yoga", new DateTimeOffset(2026, 11, 20, 8, 30, 0, TimeSpan.FromHours(2)), 60, "FlowOS abc\nText"), CancellationToken.None);

        Assert.Equal(new ZoomMeeting(8123456789L, "https://example.com/j/8123456789"), meeting);
        Assert.Equal(HttpMethod.Post, handler.Requests.Single().Method);
        Assert.Equal("https://api.zoom.us/v2/users/me/meetings", handler.Requests.Single().RequestUri!.ToString());
        using var doc = JsonDocument.Parse(bodies.Single());
        var root = doc.RootElement;
        Assert.Equal(2, root.GetProperty("type").GetInt32());
        Assert.Equal("2026-11-20T06:30:00Z", root.GetProperty("start_time").GetString());
        Assert.Equal("UTC", root.GetProperty("timezone").GetString());
        Assert.Equal(60, root.GetProperty("duration").GetInt32());
        Assert.Equal("FlowOS abc\nText", root.GetProperty("agenda").GetString());
        Assert.Equal(2, root.GetProperty("settings").GetProperty("approval_type").GetInt32());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, ZoomApiFailure.Unauthorized)]
    [InlineData(HttpStatusCode.TooManyRequests, ZoomApiFailure.RateLimited)]
    [InlineData(HttpStatusCode.BadRequest, ZoomApiFailure.Refused)]
    [InlineData(HttpStatusCode.Forbidden, ZoomApiFailure.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, ZoomApiFailure.Unknown)]
    [InlineData(HttpStatusCode.BadGateway, ZoomApiFailure.Unknown)]
    public async Task CreateMeeting_TypesEveryFailureByWhetherZoomAnswered(HttpStatusCode status, ZoomApiFailure expected)
    {
        var client = Build(Json(status, new { code = 3161, message = "Meeting hosting and scheduling capabilities are not allowed for user's.email@example.com" }));

        var ex = await Assert.ThrowsAsync<ZoomApiException>(() =>
            client.CreateMeetingAsync("tok", new ZoomMeetingSpec("t", DateTimeOffset.UnixEpoch, 30, "a"), CancellationToken.None));

        Assert.Equal(expected, ex.Failure);
        Assert.StartsWith("http_", ex.Code, StringComparison.Ordinal);
        Assert.DoesNotContain("email", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreateMeeting_WhenTheConnectionDrops_IsAnUnknownOutcome()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("connection reset"));

        var ex = await Assert.ThrowsAsync<ZoomApiException>(() =>
            Build(handler).CreateMeetingAsync("tok", new ZoomMeetingSpec("t", DateTimeOffset.UnixEpoch, 30, "a"), CancellationToken.None));

        Assert.Equal(ZoomApiFailure.Unknown, ex.Failure);
    }

    [Fact]
    public async Task CreateMeeting_WhenTheAnswerCannotBeRead_IsAnUnknownOutcome()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.Created, "<html>not json</html>");

        var ex = await Assert.ThrowsAsync<ZoomApiException>(() =>
            Build(handler).CreateMeetingAsync("tok", new ZoomMeetingSpec("t", DateTimeOffset.UnixEpoch, 30, "a"), CancellationToken.None));

        Assert.Equal(ZoomApiFailure.Unknown, ex.Failure);
    }

    [Fact]
    public async Task DeleteMeeting_TreatsAMeetingAlreadyGoneAsDone()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.NotFound, "{\"code\":3001}");

        await Build(handler).DeleteMeetingAsync("tok", 123, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, handler.Requests.Single().Method);
        Assert.Equal("https://api.zoom.us/v2/meetings/123", handler.Requests.Single().RequestUri!.ToString());
    }

    [Fact]
    public async Task DeleteMeeting_SucceedsOn204_AndFailsTypedOtherwise()
    {
        await Build(StubHttpMessageHandler.Returning(HttpStatusCode.NoContent, string.Empty)).DeleteMeetingAsync("tok", 1, CancellationToken.None);

        var ex = await Assert.ThrowsAsync<ZoomApiException>(() =>
            Build(StubHttpMessageHandler.Returning(HttpStatusCode.Forbidden, "{}")).DeleteMeetingAsync("tok", 1, CancellationToken.None));
        Assert.Equal(ZoomApiFailure.Refused, ex.Failure);
    }

    [Fact]
    public async Task ListUpcoming_ReadsEveryPage_AndKeepsTheAgendaAndJoinUrl()
    {
        var calls = 0;
        var handler = new StubHttpMessageHandler(request =>
        {
            calls++;
            var page = request.RequestUri!.Query.Contains("next_page_token=p2", StringComparison.Ordinal)
                ? new { next_page_token = "", meetings = new[] { new { id = 2L, join_url = "https://example.com/j/2", agenda = "FlowOS two" } } }
                : new { next_page_token = "p2", meetings = new[] { new { id = 1L, join_url = "https://example.com/j/1", agenda = "FlowOS one" } } };
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(page)) };
        });

        var meetings = await Build(handler).ListUpcomingMeetingsAsync("tok", CancellationToken.None);

        Assert.Equal(2, calls);
        Assert.Equal(["FlowOS one", "FlowOS two"], meetings.Select(m => m.Agenda));
        Assert.Equal(2, meetings[1].MeetingId);
        Assert.Contains("type=upcoming", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
    }
}
