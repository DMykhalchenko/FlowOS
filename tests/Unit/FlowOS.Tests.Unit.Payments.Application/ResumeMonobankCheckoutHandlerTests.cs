// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5891 — Monobank counterpart of ResumeLiqPayCheckoutHandlerTests.SettledOrder_ReturnsNull. Only LiqPay
// had this pinned; a regression here would let a settled order's checkout be resumed rather than
// refused — the same #3414 double-charge shape, on the rail Синтез actually takes payments through.
public sealed class ResumeMonobankCheckoutHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private const string OrderRef = "mono-booking-resume-settled";
    private const string WebHookUrl = "https://flowos.app/payments/mono/callback";
    private const string ReturnUrl = "https://flowos.app/s/syntez/book/slot?booked=b";

    [Fact]
    public async Task SettledOrder_ReturnsNull()
    {
        var payments = new SeedablePaymentRepository();
        var orders = new SeedableOrderRepository();

        // The exact checkout already issued — the row the handler under test must refuse to hand back once
        // it is settled.
        await new CreateMonobankInvoiceHandler(
                payments, new OrderProvisioner(orders), new FakeMonobankApiClient(),
                new ResumeCredentialResolver(), new OnlineCheckoutConnectionRepository(), new ResumeAlwaysProEntitlement())
            .HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, OrderRef, 10000, "Class", WebHookUrl, ReturnUrl),
                CancellationToken.None);

        var order = await orders.FindBySubjectRefAsync(Tenant, OrderRef, CancellationToken.None);
        var attempt = (await payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None)).Single();
        attempt.MarkCompleted("mono-txn", DateTimeOffset.UtcNow);

        var resumed = await new ResumeMonobankCheckoutHandler(payments, orders)
            .HandleAsync(new ResumeMonobankCheckoutQuery(Tenant, OrderRef), CancellationToken.None);

        Assert.Null(resumed);
    }

    // #10937 B5 — a declined card is retried on the SAME hosted page: while the invoice still accepts a payment, a FAILED attempt hands its page back and no second invoice is minted.
    [Theory]
    [InlineData(10, false, true)]    // ten minutes in, not lapsed: the same page
    [InlineData(120, false, false)]  // two hours in: the invoice is dead at the provider (validity 3600 s) — a fresh one may open
    [InlineData(10, true, false)]    // lapsed (the seat is released): not offered again
    public async Task FailedAttempt_IsResumedOnlyWhileItsInvoiceIsLive(int minutesAfterCreation, bool lapsed, bool expectResumed)
    {
        var payments = new SeedablePaymentRepository();
        var orders = new SeedableOrderRepository();
        await new CreateMonobankInvoiceHandler(
                payments, new OrderProvisioner(orders), new FakeMonobankApiClient(),
                new ResumeCredentialResolver(), new OnlineCheckoutConnectionRepository(), new ResumeAlwaysProEntitlement())
            .HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-booking-failed-live", 10000, "Class", WebHookUrl, ReturnUrl),
                CancellationToken.None);
        var order = await orders.FindBySubjectRefAsync(Tenant, "mono-booking-failed-live", CancellationToken.None);
        var attempt = (await payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None)).Single();
        var now = attempt.CreatedAt + TimeSpan.FromMinutes(minutesAfterCreation);
        attempt.MarkFailedByMonobank("payment.provider_failed", "{}", attempt.CreatedAt + TimeSpan.FromMinutes(1));
        if (lapsed)
            attempt.LapseAfterFailure(attempt.CreatedAt + TimeSpan.FromMinutes(2));

        var resumed = await new ResumeMonobankCheckoutHandler(payments, orders, new FixedTime(now))
            .HandleAsync(new ResumeMonobankCheckoutQuery(Tenant, "mono-booking-failed-live"), CancellationToken.None);

        Assert.Equal(expectResumed, resumed is not null);
        if (expectResumed)
            Assert.Equal(attempt.MonobankPageUrl, resumed!.PageUrl);
    }

    // The status view asks the same question: a live failed invoice is resumed, never re-opened (the money rule both Web call sites ask).
    [Fact]
    public void StatusView_LiveFailedInvoice_CanResume_AndCannotOpenASecondCheckout()
    {
        var live = new PaymentStatusView(PaymentStatus.Failed, 10000, "payment.provider_failed", 10000, PaymentStatus.Failed, 10000, FailedAttemptInvoiceLive: true);
        var dead = live with { FailedAttemptInvoiceLive = false };

        Assert.True(live.CanResumeCheckout);
        Assert.False(live.CanOpenCheckout);
        Assert.False(dead.CanResumeCheckout);
        Assert.True(dead.CanOpenCheckout);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
