// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5385 — the pubkey fetch is a merchant API call like invoice/create and the wallet/status queries, and
// every one of those is authenticated by the X-Token HEADER (MonobankBillingProviderTests /
// MonobankBillingHttpTransportTests both pin it the same way). This one was built without it: Monobank
// rejected the unauthenticated GET with 400, every webhook signature came back "unverified", and no
// Subscription ever activated through this acquirer — confirmed live on staging, 0 rows ever in
// platform.processed_billing_callbacks.
public sealed class MonobankBillingPublicKeyCacheTests
{
    [Fact]
    public async Task GetPublicKey_SendsTheMerchantToken_LikeEveryOtherMonobankCall()
    {
        var pem = "-----BEGIN PUBLIC KEY-----\nabc\n-----END PUBLIC KEY-----";
        var cache = Cache(pem, out var handler);

        await cache.GetPublicKeyAsync(CancellationToken.None);

        Assert.Equal("merchant-token", handler.CapturedToken);
    }

    [Fact]
    public async Task GetPublicKey_DecodesTheBase64Pem()
    {
        var pem = "-----BEGIN PUBLIC KEY-----\nabc\n-----END PUBLIC KEY-----";
        var cache = Cache(pem, out _);

        var result = await cache.GetPublicKeyAsync(CancellationToken.None);

        Assert.Equal(pem, result);
    }

    private static MonobankBillingPublicKeyCache Cache(string pem, out StubHandler handler)
    {
        var body = $$"""{"key":"{{Convert.ToBase64String(Encoding.UTF8.GetBytes(pem))}}"}""";
        var stub = new StubHandler(HttpStatusCode.OK, body);
        handler = stub;

        var http = new HttpClient(stub) { BaseAddress = new Uri("https://api.monobank.test/") };
        var factory = new SingleClientFactory(http);

        return new MonobankBillingPublicKeyCache(
            factory,
            TimeProvider.System,
            Options.Create(new PlatformBillingOptions
            {
                Provider = PlatformBillingProviders.Monobank,
                MonobankToken = "merchant-token",
                Description = "FlowOS Pro",
                ServerCallbackUrl = "https://flowos.in.ua/platform/billing/callback",
            }));
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public string? CapturedToken { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CapturedToken = request.Headers.TryGetValues("X-Token", out var values)
                ? string.Join(',', values)
                : null;

            return Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            });
        }
    }
}
