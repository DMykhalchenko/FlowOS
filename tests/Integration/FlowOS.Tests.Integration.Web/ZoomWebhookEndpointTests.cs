// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Integrations.Application.Zoom;
using FlowOS.Modules.Integrations.Domain.Zoom;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// Z3 (#10375, DEC-411) — /webhooks/zoom against the real host: Zoom's challenge, the signature on every other delivery, and the one-time storing of a participant event of a meeting FlowOS made. IntegrationsDbContext
// is EF in-memory. The expected signatures are computed here with System.Security.Cryptography, not with the code under test.
public sealed class ZoomWebhookEndpointTests : IClassFixture<ZoomWebFactory>
{
    private const long MeetingId = 82825464015;
    private readonly ZoomWebFactory _factory;

    public ZoomWebhookEndpointTests(ZoomWebFactory factory) => _factory = factory;

    private static string Hmac(string secret, string message)
        => Convert.ToHexString(new HMACSHA256(Encoding.UTF8.GetBytes(secret)).ComputeHash(Encoding.UTF8.GetBytes(message))).ToLowerInvariant();

    private static HttpRequestMessage Signed(string body, string secret = ZoomWebFactory.WebhookSecret, DateTimeOffset? at = null, string? signature = null)
    {
        var ts = (at ?? TimeProvider.System.GetUtcNow()).ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/zoom") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add("x-zm-request-timestamp", ts);
        request.Headers.Add("x-zm-signature", signature ?? "v0=" + Hmac(secret, $"v0:{ts}:{body}"));
        return request;
    }

    // Zoom's shape for these two events (its reference, read 2026-11-14), WITH the personal fields Zoom sends — a name, an e-mail, a phone number — so a test can show they are not kept.
    private static string ParticipantBody(string kind, string meetingId, string participantUuid, string registrantId, string time)
    {
        var participant = new Dictionary<string, object>
        {
            ["user_id"] = "1",
            ["user_name"] = "Олена Коваль",
            ["email"] = "olena@example.com",
            ["participant_uuid"] = participantUuid,
            ["registrant_id"] = registrantId,
            ["phone_number"] = "380501234567",
            [kind == "joined" ? "join_time" : "leave_time"] = time,
        };
        return JsonSerializer.Serialize(new
        {
            @event = $"meeting.participant_{kind}",
            event_ts = 1626230691572L,
            payload = new { account_id = "acc", @object = new { id = meetingId, uuid = "meeting-uuid-1", host_id = "host", topic = "Zoom Z1 walk", type = 2, duration = 60, participant } },
        });
    }

    private async Task<PlatformActorId> SeedMeetingAsync(long meetingId)
    {
        var host = PlatformActorId.New();
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
        var request = ZoomMeetingRequest.Begin(host, Guid.NewGuid(), TimeProvider.System.GetUtcNow());
        request.MarkCreated(meetingId, "https://example.com/j/" + meetingId, TimeProvider.System.GetUtcNow());
        db.ZoomMeetingRequests.Add(request);
        await db.SaveChangesAsync();
        return host;
    }

    private async Task<List<ZoomParticipantEvent>> StoredAsync(long meetingId)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>().ZoomParticipantEvents.Where(e => e.MeetingId == meetingId).ToListAsync();
    }

    private HttpClient Client() => _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    [Fact]
    public async Task WithTheFlagOff_TheEndpointIsNotFound()
    {
        using var off = new ZoomWebFactory(flagOn: false);
        using var client = off.CreateClient();

        var response = await client.SendAsync(Signed("{}"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task WithNoSecretTokenConfigured_TheEndpointIsUnavailable_NotOpen()
    {
        using var unconfigured = new ZoomWebFactory(configureZoom: false);
        using var client = unconfigured.CreateClient();

        var response = await client.SendAsync(Signed("{}", secret: "anything"));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task TheValidationChallenge_IsAnsweredWithTheHmacOfThePlainToken()
    {
        const string plain = "qgg8vlvZRS6UYooatFL8Aw";
        using var client = Client();

        var response = await client.PostAsync("/webhooks/zoom", new StringContent($$"""{"payload":{"plainToken":"{{plain}}"},"event_ts":1654503849680,"event":"endpoint.url_validation"}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(plain, doc.RootElement.GetProperty("plainToken").GetString());
        Assert.Equal(Hmac(ZoomWebFactory.WebhookSecret, plain), doc.RootElement.GetProperty("encryptedToken").GetString());
    }

    [Fact]
    public async Task AChallengeWithNoPlainToken_IsABadRequest()
    {
        using var client = Client();

        var response = await client.PostAsync("/webhooks/zoom", new StringContent("""{"payload":{},"event":"endpoint.url_validation"}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ADeliveryWithAWrongSignature_IsUnauthorized_AndStoresNothing()
    {
        await SeedMeetingAsync(MeetingId + 1);
        using var client = Client();
        var body = ParticipantBody("joined", (MeetingId + 1).ToString(), "p-wrong", "r-1", "2026-11-14T19:00:00Z");

        var wrongSecret = await client.SendAsync(Signed(body, secret: "not-the-secret"));
        var noSignature = await client.SendAsync(Signed(body, signature: "v0=00"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongSecret.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, noSignature.StatusCode);
        Assert.Empty(await StoredAsync(MeetingId + 1));
    }

    [Fact]
    public async Task ATrueSignatureOnAStaleDelivery_IsUnauthorized()
    {
        using var client = Client();

        var response = await client.SendAsync(Signed(ParticipantBody("joined", MeetingId.ToString(), "p", "r", "2026-11-14T19:00:00Z"), at: TimeProvider.System.GetUtcNow().AddMinutes(-10)));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AJoinAndALeave_AreStoredOnce_UnderTheHost_AndRepeatedDeliveriesAddNothing()
    {
        var meeting = MeetingId + 10;
        var host = await SeedMeetingAsync(meeting);
        using var client = Client();
        var joined = ParticipantBody("joined", meeting.ToString(), "p-1", "reg-1", "2026-11-14T19:00:00Z");
        var left = ParticipantBody("left", meeting.ToString(), "p-1", "reg-1", "2026-11-14T19:58:00Z");

        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Signed(joined))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Signed(joined))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Signed(left))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(Signed(left))).StatusCode);

        var stored = await StoredAsync(meeting);
        Assert.Equal(2, stored.Count);
        Assert.All(stored, e => Assert.Equal(host, e.ActorId));
        Assert.Equal(["Joined", "Left"], stored.OrderBy(e => e.OccurredAt).Select(e => e.Kind.ToString()));
        Assert.All(stored, e => Assert.Equal("reg-1", e.RegistrantId));
        Assert.Equal(TimeSpan.FromMinutes(58), stored.Single(e => e.Kind == ZoomParticipantEventKind.Left).OccurredAt - stored.Single(e => e.Kind == ZoomParticipantEventKind.Joined).OccurredAt);
    }

    [Fact]
    public async Task TheEventsNameEmailAndPhone_AreNeverStored()
    {
        var meeting = MeetingId + 20;
        await SeedMeetingAsync(meeting);
        using var client = Client();

        await client.SendAsync(Signed(ParticipantBody("joined", meeting.ToString(), "p-pii", "reg-1", "2026-11-14T19:00:00Z")));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IntegrationsDbContext>();
        var columns = db.Model.FindEntityType(typeof(ZoomParticipantEvent))!.GetProperties().Select(p => p.GetColumnName()).ToArray();
        Assert.DoesNotContain(columns, c => c.Contains("name", StringComparison.OrdinalIgnoreCase) || c.Contains("email", StringComparison.OrdinalIgnoreCase) || c.Contains("phone", StringComparison.OrdinalIgnoreCase));
        var row = Assert.Single(await StoredAsync(meeting));
        Assert.DoesNotContain("Олена", JsonSerializer.Serialize(row));
        Assert.DoesNotContain("olena@example.com", JsonSerializer.Serialize(row));
        Assert.DoesNotContain("380501234567", JsonSerializer.Serialize(row));
    }

    [Fact]
    public async Task AnAuthenticEventOfAMeetingFlowOsDidNotMake_IsAnsweredOk_AndKeepsNothing()
    {
        using var client = Client();

        var response = await client.SendAsync(Signed(ParticipantBody("joined", "5550001111", "p-x", "r-x", "2026-11-14T19:00:00Z")));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(await StoredAsync(5550001111));
    }

    [Fact]
    public async Task AnAuthenticEventThatIsNotAParticipantEvent_IsAnsweredOk_SoZoomDoesNotRetryIt()
    {
        using var client = Client();

        var response = await client.SendAsync(Signed("""{"event":"meeting.started","event_ts":1626230691572,"payload":{"object":{"id":"1","uuid":"u"}}}"""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AMalformedBody_IsABadRequest()
    {
        using var client = Client();

        var response = await client.PostAsync("/webhooks/zoom", new StringContent("not json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task ATwoMeetingsEvents_NeverCrossHosts()
    {
        var meetingA = MeetingId + 30;
        var meetingB = MeetingId + 31;
        var hostA = await SeedMeetingAsync(meetingA);
        var hostB = await SeedMeetingAsync(meetingB);
        using var client = Client();

        await client.SendAsync(Signed(ParticipantBody("joined", meetingA.ToString(), "p-a", "reg-a", "2026-11-14T19:00:00Z")));
        await client.SendAsync(Signed(ParticipantBody("joined", meetingB.ToString(), "p-b", "reg-b", "2026-11-14T19:00:00Z")));

        Assert.Equal(hostA, Assert.Single(await StoredAsync(meetingA)).ActorId);
        Assert.Equal(hostB, Assert.Single(await StoredAsync(meetingB)).ActorId);
    }
}
