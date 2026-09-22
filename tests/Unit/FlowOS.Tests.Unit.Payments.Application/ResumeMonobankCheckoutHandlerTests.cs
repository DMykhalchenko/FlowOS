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
}
