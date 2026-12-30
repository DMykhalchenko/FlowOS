// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.GDPR;
using FlowOS.Web.Payments;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// Reproduction from the second Payments audit (#8608, docs/audit/payments-audit.md), AUD-PAYM-017, fixed in #9009: the
// endpoint resolved the payer id after Client.Erase() had cleared the link. It lives in this project, and not in a
// Payments one, because the defect is in how Web composes CRM and Payments: no Payments test project references CRM or Web.
//
// It runs the REAL endpoint delegate of POST /admin/gdpr/erase/{clientId} (GdprEndpoints.MapGdprEndpoints) with the real
// EraseClientDataHandler, PaymentPayerResolver, EraseStoredPaymentTokensHandler and ErasePaymentRecordsForClientHandler;
// only the four repositories are NSubstitute doubles. The doubles hand back the same tracked instance on every read, which
// is also what EF does inside one request scope.
public sealed class PaymentsErasureEndpointAuditReproTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Billed(StoredPaymentMethod Method, Order Order, Payment Payment);

    private static Billed BilledUnder(PaymentClientId payer)
    {
        var method = StoredPaymentMethod.Save(Tenant, payer, PaymentProvider.Monobank, new ProviderToken("card-token-8608"),
            "hash-8608", new MaskedCardDisplay("Visa", "4242", null, null), Now);
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), payer, "booking-8608-erase", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(Tenant, order.Id, payer, "order-8608-erase", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        return new Billed(method, order, payment);
    }

    // Runs the endpoint exactly as a request would reach it and returns its status code.
    private static async Task<int> PostEraseAsync(Client client, Billed billed, PaymentClientId billedUnder)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(client.Id, Tenant, Arg.Any<CancellationToken>()).Returns(client);

        var methods = Substitute.For<IStoredPaymentMethodRepository>();
        methods.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<StoredPaymentMethod>>(
                call.ArgAt<PaymentClientId>(1) == billedUnder && call.ArgAt<TenantId>(0) == Tenant ? [billed.Method] : []));

        var orders = Substitute.For<IOrderRepository>();
        orders.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Order>>(call.Arg<PaymentClientId>() == billedUnder ? [billed.Order] : []));

        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Payment>>(call.Arg<PaymentClientId>() == billedUnder ? [billed.Payment] : []));

        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton(clients);
        builder.Services.AddSingleton(methods);
        builder.Services.AddSingleton(orders);
        builder.Services.AddSingleton(payments);
        builder.Services.AddSingleton(Substitute.For<FlowOS.Modules.Payments.Application.Queries.IDiscountCouponRepository>());
        builder.Services.AddSingleton<TimeProvider>(new FixedClock());
        builder.Services.AddScoped<EraseClientDataHandler>();
        builder.Services.AddScoped<GetClientQueryHandler>();
        builder.Services.AddScoped<IPaymentPayerResolver, PaymentPayerResolver>();
        builder.Services.AddScoped<EraseStoredPaymentTokensHandler>();
        builder.Services.AddScoped<ErasePaymentRecordsForClientHandler>();
        await using var app = builder.Build();
        app.MapGdprEndpoints();

        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(d => d.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(e => e.RoutePattern.RawText == "/admin/gdpr/erase/{clientId:guid}");

        await using var scope = app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("tenant_id", Tenant.Value.ToString())], "test"));
        context.Request.RouteValues["clientId"] = client.Id.Value.ToString();
        context.Response.Body = new MemoryStream();

        await endpoint.RequestDelegate!(context);
        return context.Response.StatusCode;
    }

    // The common case: a student with an account. Payments bills the PLATFORM ACTOR linked to the CRM client
    // (PaymentPayerResolver), and Client.Erase() clears that link - before the endpoint asks the resolver which id to erase.
    [Fact]
    public async Task EraseEndpoint_ForAClientLinkedToAnAccount_ErasesTheCardTokenAndTheLedgerBilledUnderThatAccount()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var client = Client.CreateLinked(Tenant, actor, "ann@example.com", "Ann Teststudent");
        var billed = BilledUnder(PaymentClientId.ForPlatformActor(actor));

        var status = await PostEraseAsync(client, billed, PaymentClientId.ForPlatformActor(actor));

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(client.IsErased);
        Assert.True(billed.Method.IsTokenErased, "the stored card token billed under the linked account is still chargeable");
        Assert.Equal(string.Empty, billed.Order.Description);
        Assert.Null(billed.Payment.ClientDisplayName);
    }

    // #12067 — the host's own write paths (a desk payment, a comp, a pay link) bill ForCrmClient even for a linked client, so the
    // erase also looks under the CRM-kind id: the card saved there loses its token and the ledger stops naming the person.
    [Fact]
    public async Task EraseEndpoint_ForALinkedClient_AlsoErasesWhatTheHostRecordedUnderTheClientId()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var client = Client.CreateLinked(Tenant, actor, "ann@example.com", "Ann Teststudent");
        var hostRecorded = PaymentClientId.ForCrmClient(client.Id.Value);
        var billed = BilledUnder(hostRecorded);

        var status = await PostEraseAsync(client, billed, hostRecorded);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(client.IsErased);
        Assert.True(billed.Method.IsTokenErased, "the card the host saved under the client id is still chargeable");
        Assert.Equal(string.Empty, billed.Order.Description);
        Assert.Null(billed.Payment.ClientDisplayName);
    }

    // #9009 — a retry after a completed erasure answers 200 and leaves the erased state alone. It cannot reach the rows a
    // second time: the link is gone, so the resolver now answers the CRM-kind id, under which nothing was billed.
    [Fact]
    public async Task EraseEndpoint_RetriedForAnAlreadyErasedLinkedClient_Answers200AndKeepsTheErasure()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var client = Client.CreateLinked(Tenant, actor, "ann@example.com", "Ann Teststudent");
        var billed = BilledUnder(PaymentClientId.ForPlatformActor(actor));

        var first = await PostEraseAsync(client, billed, PaymentClientId.ForPlatformActor(actor));
        var retry = await PostEraseAsync(client, billed, PaymentClientId.ForPlatformActor(actor));

        Assert.Equal(StatusCodes.Status200OK, first);
        Assert.Equal(StatusCodes.Status200OK, retry);
        Assert.True(client.IsErased);
        Assert.Null(client.LinkedActorId);
        Assert.True(billed.Method.IsTokenErased);
        Assert.Equal(string.Empty, billed.Order.Description);
        Assert.Null(billed.Payment.ClientDisplayName);
    }

    // #9009 — the same retry for a client with no account: the CRM-kind id survives the erase, so a repeat is a clean no-op.
    [Fact]
    public async Task EraseEndpoint_RetriedForAnAlreadyErasedClientWithNoAccount_Answers200AndKeepsTheErasure()
    {
        var client = Client.Create(Tenant, "Ann", "Teststudent", "ann@example.com", gdprConsentGiven: true);
        var billedUnder = PaymentClientId.ForCrmClient(client.Id.Value);
        var billed = BilledUnder(billedUnder);

        await PostEraseAsync(client, billed, billedUnder);
        var retry = await PostEraseAsync(client, billed, billedUnder);

        Assert.Equal(StatusCodes.Status200OK, retry);
        Assert.True(client.IsErased);
        Assert.True(billed.Method.IsTokenErased);
        Assert.Equal(string.Empty, billed.Order.Description);
        Assert.Null(billed.Payment.ClientDisplayName);
    }

    // Control: a client with no account is billed under the CRM client id, which Client.Erase() does not touch - the
    // same endpoint, the same handlers, and the erasure reaches Payments. So the test above cannot be failing because the
    // harness never reaches the Payments handlers.
    [Fact]
    public async Task EraseEndpoint_ForAClientWithNoAccount_ErasesTheCardTokenAndTheLedgerBilledUnderTheCrmClient()
    {
        var client = Client.Create(Tenant, "Ann", "Teststudent", "ann@example.com", gdprConsentGiven: true);
        var billedUnder = PaymentClientId.ForCrmClient(client.Id.Value);
        var billed = BilledUnder(billedUnder);

        var status = await PostEraseAsync(client, billed, billedUnder);

        Assert.Equal(StatusCodes.Status200OK, status);
        Assert.True(billed.Method.IsTokenErased);
        Assert.Equal(string.Empty, billed.Order.Description);
        Assert.Null(billed.Payment.ClientDisplayName);
    }
}
