using System.Net;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #3180f — the outbound transport mapping, exercised against a stubbed HttpMessageHandler so no live LiqPay
// call ever reaches CI. The one invariant that matters most on the money path: a transport-level problem
// (5xx, network, timeout) is NEVER reported as a charge outcome — it is TransportError, and the caller leaves
// the charge in-flight rather than dunning.
public sealed class LiqPayBillingHttpTransportTests
{
    private static LiqPayBillingHttpTransport Transport(HttpMessageHandler handler)
        => new(new HttpClient(handler) { BaseAddress = new Uri("https://liqpay.test/") });

    [Fact]
    public async Task A2xx_IsDelivered_AndPostsDataAndSignatureAsForm()
    {
        string? bodyPosted = null;
        var handler = new StubHandler(async req =>
        {
            bodyPosted = await req.Content!.ReadAsStringAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"status\":\"success\"}") };
        });

        var result = await Transport(handler).PostAsync(new BillingProviderRequest("the_data", "the_sig"), CancellationToken.None);

        Assert.Equal(BillingTransportOutcome.Delivered, result.Outcome);
        Assert.Contains("data=the_data", bodyPosted);
        Assert.Contains("signature=the_sig", bodyPosted);
    }

    [Fact]
    public async Task A5xx_IsATransportError_NotACharge()
    {
        var handler = new StubHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));

        var result = await Transport(handler).PostAsync(new BillingProviderRequest("d", "s"), CancellationToken.None);

        Assert.Equal(BillingTransportOutcome.TransportError, result.Outcome);
    }

    [Fact]
    public async Task ANetworkError_IsATransportError()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException("connection refused"));

        var result = await Transport(handler).PostAsync(new BillingProviderRequest("d", "s"), CancellationToken.None);

        Assert.Equal(BillingTransportOutcome.TransportError, result.Outcome);
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => respond(request);
    }
}
