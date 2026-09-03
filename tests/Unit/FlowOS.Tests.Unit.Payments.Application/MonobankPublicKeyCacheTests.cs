using System.Net;
using System.Text;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5051 — GET /api/merchant/pubkey is an AUTHENTICATED endpoint. This class called it with no X-Token at
// all, which the doc documents as a 400, and there was no test of it whatsoever: the miss was invisible
// because a failed key fetch is indistinguishable downstream from a forged callback.
//
// Also pins the cache's refetch economics, which are a security property rather than an optimisation —
// /payments/mono/callback is anonymous, so a forged signature must not be able to force an outbound
// request to monobank.
public sealed class MonobankPublicKeyCacheTests
{
    // Base64 of a PEM block, exactly the shape the endpoint returns.
    private const string KeyAsTheApiReturnsIt =
        "LS0tLS1CRUdJTiBQVUJMSUMgS0VZLS0tLS0KTUZrd0V3WUhLb1pJemowQ0FRWUlLb1pJemowREFRY0RRZ0FFQUc1LzZ3NnZubGJZb0ZmRHlYWE4vS29CbVVjTgo3NWJSUWg4MFBhaEdldnJoanFCQnI3OXNSS0JSbnpHODFUZVQ5OEFOakU1c0R3RmZ5Znhub0ZJcmZBPT0KLS0tLS1FTkQgUFVCTElDIEtFWS0tLS0tCg==";

    private static readonly DateTimeOffset Now = new(2026, 9, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task SendsTheMerchantTokenAsXToken()
    {
        var (cache, handler, _) = Cache();

        await cache.GetPublicKeyAsync("merchant-token-1", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("merchant-token-1", Assert.Single(request.Headers.GetValues("X-Token")));
        Assert.Equal("https://api.monobank.ua/api/merchant/pubkey", request.RequestUri!.ToString());
    }

    [Fact]
    public async Task DecodesTheBase64Response_IntoAnImportablePemBlock()
    {
        var (cache, _, _) = Cache();

        var pem = await cache.GetPublicKeyAsync("tok", CancellationToken.None);

        Assert.StartsWith("-----BEGIN PUBLIC KEY-----", pem, StringComparison.Ordinal);
        using var ecdsa = System.Security.Cryptography.ECDsa.Create();
        ecdsa.ImportFromPem(pem); // the operation that threw before #5050 — must not now
    }

    [Fact]
    public async Task SecondReadIsServedFromCache()
    {
        var (cache, handler, _) = Cache();

        await cache.GetPublicKeyAsync("tok", CancellationToken.None);
        await cache.GetPublicKeyAsync("tok", CancellationToken.None);

        Assert.Single(handler.Requests); // "Кожного разу робити запит на отримання ключа не треба"
    }

    // The defence against a forged-callback loop turning into a request flood: an entry too young to
    // have rotated is not dropped, and the caller is told so.
    [Fact]
    public async Task InvalidateWithinTheCooldown_IsRefused_AndKeepsTheKey()
    {
        var (cache, handler, _) = Cache();
        await cache.GetPublicKeyAsync("tok", CancellationToken.None);

        Assert.False(cache.Invalidate("tok"));

        await cache.GetPublicKeyAsync("tok", CancellationToken.None);
        Assert.Single(handler.Requests); // still cached — no second fetch was bought
    }

    // ...but a genuine rotation still recovers: past the cooldown the entry is dropped and re-fetched.
    [Fact]
    public async Task InvalidateAfterTheCooldown_DropsTheKey_AndTheNextReadRefetches()
    {
        var (cache, handler, clock) = Cache();
        await cache.GetPublicKeyAsync("tok", CancellationToken.None);

        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(cache.Invalidate("tok"));

        await cache.GetPublicKeyAsync("tok", CancellationToken.None);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public void InvalidateAnUnknownToken_IsRefused()
    {
        var (cache, _, _) = Cache();

        Assert.False(cache.Invalidate("never-fetched"));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]   // "Токен відсутній" — what this client used to provoke
    [InlineData(HttpStatusCode.Forbidden)]    // invalid token
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task ANonSuccessResponse_IsReportedAsNotConfigured(HttpStatusCode status)
    {
        var (cache, _, _) = Cache(status: status);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetPublicKeyAsync("tok", CancellationToken.None));
        Assert.Equal("payment.monobank_not_configured", error.Message);
    }

    // A 200 carrying something that is not JSON — a proxy or WAF interstitial. Must land in the same
    // classified error as every other failure of this fetch, not escape as a raw JsonException that the
    // anonymous callback endpoint would surface as an unclassified 500.
    [Fact]
    public async Task ANonJsonBody_IsReportedAsNotConfigured()
    {
        var (cache, _, _) = Cache(body: "<html>blocked</html>", contentType: "text/html");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => cache.GetPublicKeyAsync("tok", CancellationToken.None));
        Assert.Equal("payment.monobank_not_configured", error.Message);
    }

    private static (MonobankPublicKeyCache Cache, RecordingHandler Handler, AdvanceableClock Clock) Cache(
        HttpStatusCode status = HttpStatusCode.OK, string? body = null, string contentType = "application/json")
    {
        var handler = new RecordingHandler(status, body ?? $$"""{"key":"{{KeyAsTheApiReturnsIt}}"}""", contentType);
        var clock = new AdvanceableClock(Now);
        return (new MonobankPublicKeyCache(new HttpClient(handler), clock), handler, clock);
    }

    private sealed class RecordingHandler(HttpStatusCode status, string body, string contentType) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, contentType),
            });
        }
    }

    private sealed class AdvanceableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
