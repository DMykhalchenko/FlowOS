using System.Net;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Logging;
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

    private sealed class RecordingLogger : ILogger<MetaGraphOAuthClient>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }

    // #5374 — «no usable Page» used to be silent. When the list ends up empty the client writes what tells the causes apart: how many items
    // Meta sent and which permissions the token carries — and never the token itself.
    [Fact]
    public async Task GetPagesAsync_WhenNoUsablePage_LogsTheItemCountAndTheGrantedPermissions_NeverTheToken()
    {
        var handler = new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/me/accounts", StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"data":[{"id":"1","name":"No token page"}]}""") }
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"data":[{"permission":"pages_show_list","status":"granted"},{"permission":"pages_messaging","status":"declined"}]}"""),
            });
        var logger = new RecordingLogger();
        var client = new MetaGraphOAuthClient(new HttpClient(handler), Options.Create(new MetaAppOptions
        {
            AppId = "app-id",
            AppSecret = "app-secret",
            GraphApiBaseUrl = "https://graph.example.test/v19.0",
        }), logger);

        var pages = await client.GetPagesAsync("secret-user-token", CancellationToken.None);

        Assert.Empty(pages);
        var line = Assert.Single(logger.Messages);
        Assert.Contains("1 item(s) returned", line);
        Assert.Contains("pages_show_list:granted", line);
        Assert.Contains("pages_messaging:declined", line);
        Assert.DoesNotContain("secret-user-token", line);
    }

    [Fact]
    public async Task GetPagesAsync_WhenAPageIsUsable_WritesNothingToTheLog()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"data":[{"id":"1","name":"P","access_token":"t"}]}""");
        var logger = new RecordingLogger();
        var client = new MetaGraphOAuthClient(new HttpClient(handler), Options.Create(new MetaAppOptions
        {
            AppId = "app-id",
            AppSecret = "app-secret",
            GraphApiBaseUrl = "https://graph.example.test/v19.0",
        }), logger);

        Assert.Single(await client.GetPagesAsync("user-token", CancellationToken.None));

        Assert.Empty(logger.Messages);
    }

    // Meta v2 L2 (#10243) — /debug_token names the token's kind; the app token signs the question.
    [Theory]
    [InlineData("""{"data":{"type":"SYSTEM_USER","is_valid":true}}""", MetaTokenGrant.BusinessSystemUser)]
    [InlineData("""{"data":{"type":"USER","is_valid":true}}""", MetaTokenGrant.User)]
    public async Task GetTokenGrantAsync_ReadsTheKindFromDebugToken(string body, MetaTokenGrant expected)
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, body);

        var grant = await Make(handler).GetTokenGrantAsync("exchanged-token", CancellationToken.None);

        Assert.Equal(expected, grant);
        var query = System.Web.HttpUtility.ParseQueryString(Assert.Single(handler.Requests).RequestUri!.Query);
        Assert.EndsWith("/debug_token", handler.Requests[0].RequestUri!.AbsolutePath, StringComparison.Ordinal);
        Assert.Equal("exchanged-token", query["input_token"]);
        Assert.Equal("app-id|app-secret", query["access_token"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, """{"data":{"type":"PAGE"}}""")]
    [InlineData(HttpStatusCode.OK, """{"data":{}}""")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.BadRequest, """{"error":{"message":"Invalid OAuth access token."}}""")]
    public async Task GetTokenGrantAsync_AnythingButUserOrSystemUser_IsUnknown(HttpStatusCode status, string body)
    {
        var grant = await Make(StubHttpMessageHandler.Returning(status, body)).GetTokenGrantAsync("t", CancellationToken.None);

        Assert.Null(grant);
    }
}
