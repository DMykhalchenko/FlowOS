// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Web.Analytics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #12756 — the one purchase FlowOS counts is its own subscription sale.
public sealed class Ga4PurchaseOnSubscriptionCheckoutPaidHandlerTests
{
    private const string Nonce = "0123456789abcdef0123456789abcdef";
    private const string SubjectId = "aaaabbbbccccddddeeeeffff00001111";

    [Fact]
    public async Task APaidCheckout_IsSentAsPurchase_WithoutNamingTheSubscriber()
    {
        var http = new RecordingHandler();
        var handler = new Ga4PurchaseOnSubscriptionCheckoutPaidHandler(new Ga4ConversionSender(
            new FixedClients(new HttpClient(http)),
            Options.Create(new Ga4Options { MeasurementId = "G-SC3HPLQF37", ApiSecret = "s", Endpoint = "https://ga.test/mp/collect" }),
            NullLogger<Ga4ConversionSender>.Instance));

        await handler.HandleAsync(OutboxMessage.For(
            null, handler.EventType,
            JsonSerializer.Serialize(new
            {
                OrderId = $"plat:capture:studio:{SubjectId}:{Nonce}:month",
                AmountKopecks = 150000L,
                ClientId = "11.22",
                SessionId = "1700000000",
                AdConsent = false,
            }),
            DateTimeOffset.UnixEpoch), CancellationToken.None);

        var body = Assert.Single(http.Bodies);
        Assert.Contains("\"purchase\"", body);
        Assert.Contains(Nonce, body);
        Assert.DoesNotContain(SubjectId, body);
        Assert.Contains("1500", body);
    }

    private sealed class FixedClients(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Bodies { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }
    }
}
