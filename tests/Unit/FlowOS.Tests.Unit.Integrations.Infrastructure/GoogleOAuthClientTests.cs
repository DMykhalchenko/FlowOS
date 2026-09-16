// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Integrations.Infrastructure;

// #3173 — against a faked HTTP transport, not a live Google call, matching GoogleCalendarAdapterTests'
// convention (never Moq).
public sealed class GoogleOAuthClientTests
{
    private static GoogleOAuthClient BuildClient(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new GoogleOAuthOptions { ClientId = "client-id", ClientSecret = "client-secret" }));

    // Google's id_token is a JWT; only the payload segment matters here (GoogleOAuthClient reads it
    // without signature verification — same trust boundary as a direct token-endpoint response). Header
    // and signature are placeholders; only "sub" in the payload is ever read.
    private static string FakeIdToken(string subject)
    {
        string Segment(string json) => Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        return $"{Segment("{\"alg\":\"none\"}")}.{Segment($$"""{"sub":"{{subject}}"}""")}.sig";
    }

    [Fact]
    public async Task ExchangeCodeAsync_OnSuccess_ReturnsTokensAndSubject()
    {
        var body = JsonSerializer.Serialize(new
        {
            access_token = "access-123",
            refresh_token = "refresh-456",
            expires_in = 3600,
            id_token = FakeIdToken("google-sub-789"),
        });
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);
        var client = BuildClient(handler);

        var result = await client.ExchangeCodeAsync("auth-code", "https://flowos.in.ua/connect/integrations/google-calendar/callback", CancellationToken.None);

        Assert.Equal("access-123", result.AccessToken);
        Assert.Equal("refresh-456", result.RefreshToken);
        Assert.Equal(3600, result.ExpiresInSeconds);
        Assert.Equal("google-sub-789", result.ExternalAccountReference);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.EndsWith("/token", sent.RequestUri!.ToString());
    }

    [Fact]
    public async Task ExchangeCodeAsync_NoIdToken_ThrowsNoSubject()
    {
        var body = JsonSerializer.Serialize(new { access_token = "access-123", expires_in = 3600 });
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);
        var client = BuildClient(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ExchangeCodeAsync("auth-code", "https://flowos.in.ua/callback", CancellationToken.None));

        Assert.Contains("no_subject", ex.Message);
    }

    [Fact]
    public async Task ExchangeCodeAsync_ProviderRejects_ThrowsRejected()
    {
        var body = JsonSerializer.Serialize(new { error = "invalid_grant" });
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest, body);
        var client = BuildClient(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ExchangeCodeAsync("bad-code", "https://flowos.in.ua/callback", CancellationToken.None));

        Assert.Contains("exchange_rejected", ex.Message);
    }

    [Fact]
    public async Task ExchangeCodeAsync_TransportFailure_ThrowsUnreachable()
    {
        var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("connection refused"));
        var client = BuildClient(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.ExchangeCodeAsync("code", "https://flowos.in.ua/callback", CancellationToken.None));

        Assert.Contains("exchange_unreachable", ex.Message);
    }

    // The refresh grant never re-issues an id_token in practice, and a refresh never changes which
    // account a credential belongs to — no subject is required here, unlike the exchange grant.
    [Fact]
    public async Task RefreshAsync_OnSuccess_ReturnsTokensWithNoSubjectRequired()
    {
        var body = JsonSerializer.Serialize(new { access_token = "new-access", expires_in = 1800 });
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);
        var client = BuildClient(handler);

        var result = await client.RefreshAsync("stored-refresh-token", CancellationToken.None);

        Assert.Equal("new-access", result.AccessToken);
        Assert.Null(result.RefreshToken);
        Assert.Null(result.ExternalAccountReference);
    }

    [Fact]
    public async Task RefreshAsync_ProviderRejects_ThrowsRejected()
    {
        var body = JsonSerializer.Serialize(new { error = "invalid_grant" });
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest, body);
        var client = BuildClient(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.RefreshAsync("revoked-refresh-token", CancellationToken.None));

        Assert.Contains("refresh_rejected", ex.Message);
    }
}
