// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #14003 — a begun card payment of a plan is handed back whichever provider holds it, read through the real MembershipPurchaseClient and the real handlers.
// Before it a monobank attempt answered «nothing to resume», and the page offered to buy the same plan once more.
public sealed class MembershipPurchaseClientResumeTests
{
    private const string Reference = "membership-purchase-1";
    private static readonly DateTimeOffset Now = new(2027, 1, 12, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = new(Guid.NewGuid());
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();

    private Payment Begun()
    {
        var payer = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(_space, ConnectionOwner.Studio(_space), payer, Reference, 240_000, "Абонемент 8", Now);
        var payment = Payment.Create(_space, order.Id, payer, Reference, 240_000, "Абонемент 8", provider: PaymentProvider.Monobank);
        payment.AttachMonobankInvoice(new MonobankInvoiceId("invoice-1"), "https://pay.mbnk.biz/begun", Now);
        _orders.FindBySubjectRefAsync(_space, Reference, Arg.Any<CancellationToken>()).Returns(order);
        _payments.GetByOrderAsync(order.Id, _space, Arg.Any<CancellationToken>()).Returns([payment]);
        return payment;
    }

    private async Task<OnlineCheckoutResult?> ResumeAsync()
    {
        var services = new ServiceCollection()
            .AddSingleton(_orders).AddSingleton(_payments)
            .AddSingleton(Substitute.For<ILiqPaySignatureService>()).AddSingleton(Substitute.For<IPaymentProviderCredentialResolver>())
            .AddScoped<GetPaymentStatusByOrderIdQueryHandler>().AddScoped<ResumeLiqPayCheckoutHandler>().AddScoped<ResumeMonobankCheckoutHandler>();
        await using var provider = services.BuildServiceProvider();
        return await new MembershipPurchaseClient(provider.GetRequiredService<IServiceScopeFactory>())
            .ResumeCheckoutAsync(_space, Reference, "https://flowos.test/callback", "https://flowos.test/back", CancellationToken.None);
    }

    [Fact]
    public async Task ABegunMonobankPayment_GivesItsOwnPageBack()
    {
        var payment = Begun();

        var checkout = await ResumeAsync();

        Assert.NotNull(checkout);
        Assert.Equal((PaymentProvider.Monobank, payment.Id.Value, "https://pay.mbnk.biz/begun"), (checkout.Provider, checkout.PaymentId, checkout.MonobankRedirectUrl));
    }

    [Fact]
    public async Task APaidOne_AndOneNeverBegun_GiveNothingBack()
    {
        Assert.Null(await ResumeAsync());

        Begun().MarkCompleted("bank-1", Now);

        Assert.Null(await ResumeAsync());
    }
}
