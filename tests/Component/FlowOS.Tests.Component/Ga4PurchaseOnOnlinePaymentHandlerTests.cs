// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Analytics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #11962 (layer 2) — a completed online payment of a consented checkout is ONE GA4 purchase: transaction_id is the order (owner
// ruling 02.12), value the amount in UAH. A payment that kept no visitor sends nothing.
public sealed class Ga4PurchaseOnOnlinePaymentHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Instant = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task AConsentedCheckout_SendsOnePurchase_ForTheOrder_InUah()
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-1", 35050, "Yoga", Instant);
        var payment = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), "ref-1", 35050, "Yoga", provider: PaymentProvider.LiqPay);
        payment.RecordConversionVisitor(new ConversionVisitor("11.22", "1700000000", AdConsent: false));
        var (handler, http) = Build(payment, order);

        await handler.HandleAsync(Message(payment.Id.Value), CancellationToken.None);

        var body = Assert.Single(http.Bodies);
        using var json = JsonDocument.Parse(body);
        Assert.Equal("11.22", json.RootElement.GetProperty("client_id").GetString());
        Assert.Equal("DENIED", json.RootElement.GetProperty("consent").GetProperty("ad_user_data").GetString());
        var evt = Assert.Single(json.RootElement.GetProperty("events").EnumerateArray());
        Assert.Equal("purchase", evt.GetProperty("name").GetString());
        var p = evt.GetProperty("params");
        Assert.Equal(order.Id.Value.ToString(), p.GetProperty("transaction_id").GetString());
        Assert.Equal(350.50m, p.GetProperty("value").GetDecimal());
        Assert.Equal("UAH", p.GetProperty("currency").GetString());
        Assert.Equal("1700000000", p.GetProperty("session_id").GetString());
    }

    [Fact]
    public async Task APaymentWithNoVisitor_SendsNothing()
    {
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), PaymentClientId.ForCrmClient(Guid.NewGuid()), "booking-2", 10000, "Yoga", Instant);
        var payment = Payment.Create(Tenant, order.Id, PaymentClientId.ForCrmClient(Guid.NewGuid()), "ref-2", 10000, "Yoga", provider: PaymentProvider.LiqPay);
        var (handler, http) = Build(payment, order);

        await handler.HandleAsync(Message(payment.Id.Value), CancellationToken.None);

        Assert.Empty(http.Bodies);
    }

    private static (Ga4PurchaseOnPaymentCompletedHandler Handler, RecordingHandler Http) Build(Payment payment, Order order)
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.FindAsync(Arg.Any<PaymentId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(payment);
        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(order);
        var http = new RecordingHandler();
        var sender = new Ga4ConversionSender(
            new FixedClients(new HttpClient(http)),
            Options.Create(new Ga4Options { MeasurementId = "G-SC3HPLQF37", ApiSecret = "s", Endpoint = "https://ga.test/mp/collect" }),
            NullLogger<Ga4ConversionSender>.Instance);
        return (new Ga4PurchaseOnPaymentCompletedHandler(payments, orders, sender, NullLogger<Ga4PurchaseOnPaymentCompletedHandler>.Instance), http);
    }

    private static OutboxMessage Message(Guid paymentId) =>
        OutboxMessage.For(
            Tenant,
            typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!,
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = Tenant.Value },
                PaymentId = new { Value = paymentId },
                OrderId = "ref",
                OccurredAt = Instant,
            }),
            Instant);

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
