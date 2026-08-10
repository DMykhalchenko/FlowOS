using System.Net;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #3707 DoD: "OAuth code-exchange helper implemented and unit-testable against a faked HTTP transport
// (no live Meta call in unit tests)". No test here ever reaches graph.facebook.com — the HttpClient's
// handler is replaced with StubHttpMessageHandler.
public sealed class MetaGraphOAuthClientTests
{
    private static MetaGraphOAuthClient Make(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new MetaAppOptions
        {
            AppId = "app-id",
            AppSecret = "app-secret",
            GraphApiBaseUrl = "https://graph.example.test/v19.0",
        }));

    [Fact]
    public async Task ExchangeCodeAsync_OnSuccess_ReturnsTheAccessTokenAndExpiry()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"access_token":"page-token-abc","token_type":"bearer","expires_in":5184000}""");
        var client = Make(handler);

        var result = await client.ExchangeCodeAsync("auth-code", "https://flowos.test/callback", CancellationToken.None);

        Assert.Equal("page-token-abc", result.AccessToken);
        Assert.Equal(5184000, result.ExpiresInSeconds);
    }

    [Fact]
    public async Task ExchangeCodeAsync_SendsTheCodeAndRedirectUri_AsQueryParameters()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"access_token":"t","expires_in":1}""");
        var client = Make(handler);

        await client.ExchangeCodeAsync("my-code", "https://flowos.test/callback", CancellationToken.None);

        var sent = Assert.Single(handler.Requests);
        var query = sent.RequestUri!.Query;
        Assert.Contains("code=my-code", query);
        Assert.Contains("redirect_uri=https", query);
        Assert.Contains("client_id=app-id", query);
    }

    // Meta's error shape is a 200 OK carrying an "error" object, not an HTTP error status — a client
    // that only checks IsSuccessStatusCode would treat this as a valid token.
    [Fact]
    public async Task ExchangeCodeAsync_WhenMetaReturnsAnErrorObject_ThrowsRatherThanReturningAToken()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Invalid verification code format.","type":"OAuthException","code":100}}""");
        var client = Make(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ExchangeCodeAsync("bad-code", "https://flowos.test/callback", CancellationToken.None));
        Assert.Equal("messenger.meta_oauth_exchange_rejected", ex.Message);
    }

    [Fact]
    public async Task ExchangeCodeAsync_OnHttpErrorStatus_Throws()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest, """{"error":{"code":190}}""");
        var client = Make(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ExchangeCodeAsync("code", "https://flowos.test/callback", CancellationToken.None));
    }

    // #3709 DoD equivalent to #3707's — the studio Page adapter is unit-testable against a faked
    // transport too, never a live GET /me/accounts.
    [Fact]
    public async Task GetPagesAsync_OnSuccess_ReturnsEachPageWithItsOwnAccessToken()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"data":[{"id":"page-1","name":"Studio Sakura","access_token":"page-token-1"},{"id":"page-2","name":"Studio Annex","access_token":"page-token-2"}]}""");
        var client = Make(handler);

        var pages = await client.GetPagesAsync("user-access-token", CancellationToken.None);

        Assert.Equal(2, pages.Count);
        Assert.Equal("page-1", pages[0].Id);
        Assert.Equal("Studio Sakura", pages[0].Name);
        Assert.Equal("page-token-1", pages[0].AccessToken);
        Assert.Equal("page-2", pages[1].Id);
    }

    [Fact]
    public async Task GetPagesAsync_WhenTheAdminManagesNoPage_ReturnsAnEmptyList()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"data":[]}""");
        var client = Make(handler);

        var pages = await client.GetPagesAsync("user-access-token", CancellationToken.None);

        Assert.Empty(pages);
    }

    [Fact]
    public async Task GetPagesAsync_SkipsAnEntryMissingAnAccessToken()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"data":[{"id":"page-1","name":"No Token Page"},{"id":"page-2","name":"Studio Annex","access_token":"page-token-2"}]}""");
        var client = Make(handler);

        var pages = await client.GetPagesAsync("user-access-token", CancellationToken.None);

        var page = Assert.Single(pages);
        Assert.Equal("page-2", page.Id);
    }

    [Fact]
    public async Task GetPagesAsync_WhenMetaReturnsAnErrorObject_ThrowsRatherThanReturningPages()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK,
            """{"error":{"message":"Invalid OAuth access token.","type":"OAuthException","code":190}}""");
        var client = Make(handler);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.GetPagesAsync("bad-token", CancellationToken.None));
        Assert.Equal("messenger.meta_pages_rejected", ex.Message);
    }
}
