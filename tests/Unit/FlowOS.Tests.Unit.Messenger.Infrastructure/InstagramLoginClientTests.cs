using System.Net;
using System.Web;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// Meta v2 L1 (#10243) — Instagram API with Instagram Login, against a faked transport (no live Instagram call).
public sealed class InstagramLoginClientTests
{
    private static InstagramLoginClient Make(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler), Options.Create(new MetaAppOptions
        {
            InstagramAppId = "ig-app",
            InstagramAppSecret = "ig-secret",
            InstagramTokenUrl = "https://ig-api.example.test/oauth/access_token",
            InstagramGraphBaseUrl = "https://ig-graph.example.test/v25.0",
        }));

    [Fact]
    public async Task Exchange_PostsTheCodeSignedWithTheInstagramSecret()
    {
        string? sentBody = null;
        var handler = new StubHttpMessageHandler(request =>
        {
            sentBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"short","user_id":178,"permissions":"instagram_business_basic"}"""),
            };
        });

        var token = await Make(handler).ExchangeCodeAsync("the-code", "https://flowos.test/connect/instagram/callback", CancellationToken.None);

        Assert.Equal("short", token);
        var sent = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal("https://ig-api.example.test/oauth/access_token", sent.RequestUri!.ToString());
        var form = HttpUtility.ParseQueryString(sentBody!);
        Assert.Equal("ig-app", form["client_id"]);
        Assert.Equal("ig-secret", form["client_secret"]);
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("the-code", form["code"]);
        Assert.Equal("https://flowos.test/connect/instagram/callback", form["redirect_uri"]);
    }

    [Fact]
    public async Task Exchange_ReadsTheDataArrayShapeToo()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"data":[{"access_token":"short2","user_id":"178"}]}""");

        Assert.Equal("short2", await Make(handler).ExchangeCodeAsync("c", "r", CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"error_type":"OAuthException","code":400,"error_message":"Invalid code"}""", "messenger.instagram_exchange_rejected")]
    [InlineData(HttpStatusCode.OK, """{"user_id":178}""", "messenger.instagram_exchange_rejected")]
    [InlineData(HttpStatusCode.OK, "not json", "messenger.instagram_exchange_unparseable")]
    public async Task Exchange_ARefusalIsAKey_NeverAToken(HttpStatusCode status, string body, string key)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Make(StubHttpMessageHandler.Returning(status, body)).ExchangeCodeAsync("c", "r", CancellationToken.None));
        Assert.Equal(key, ex.Message);
    }

    [Fact]
    public async Task Profile_ReadsIdUsernameAndType_FromGraphInstagram()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"user_id":17841400000000001,"username":"olena.koval","account_type":"Media_Creator","id":"x"}""");

        var profile = await Make(handler).GetProfileAsync("short", CancellationToken.None);

        Assert.Equal("17841400000000001", profile.UserId);
        Assert.Equal("olena.koval", profile.Username);
        Assert.Equal("Media_Creator", profile.AccountType);
        var uri = Assert.Single(handler.Requests).RequestUri!;
        Assert.Equal("https://ig-graph.example.test/v25.0/me", uri.GetLeftPart(UriPartial.Path));
        Assert.Equal("user_id,username,account_type", HttpUtility.ParseQueryString(uri.Query)["fields"]);
    }

    [Fact]
    public async Task Profile_WithoutAUsername_IsRefused()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Make(StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"user_id":"178"}""")).GetProfileAsync("t", CancellationToken.None));
        Assert.Equal("messenger.instagram_profile_rejected", ex.Message);
    }
}
