// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X17 / #11261 — «Оплати → Від учнів»: once the host has kept a late payment («Зарахувати»), the failed attempt of the SAME order stops reading «Оплата не вдалася»; before it, the failed attempt is listed as ever.
public sealed class LateSettlementCreditWindowTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Moment = new(2026, 11, 19, 10, 26, 0, TimeSpan.Zero);

    private static (Payment Failed, Payment Late, IPaymentRepository Repository) AFailedAttemptAndALateSettlementOfOneOrder()
    {
        var orderId = OrderId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());

        var failed = Payment.Create(Tenant, orderId, client, "booking-1", 50000, "Йога");
        failed.AttachMonobankInvoice(new MonobankInvoiceId("inv-1"), "https://pay.example/inv-1", Moment);
        failed.MarkFailedByMonobank("mono.decline", "{}", Moment);

        var late = Payment.Create(Tenant, orderId, client, "booking-1:retry:aa", 50000, "Йога");
        late.AttachMonobankInvoice(new MonobankInvoiceId("inv-2"), "https://pay.example/inv-2", Moment);
        late.MarkFailedByMonobank("mono.decline", "{}", Moment);
        late.LapseAfterFailure(Moment.AddMinutes(1));
        late.MarkCompletedByMonobankAfterFailure("{}", Moment.AddMinutes(4));

        var repository = Substitute.For<IPaymentRepository>();
        repository.GetByTenantInWindowAsync(Tenant, Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([failed, late]));
        repository.GetByOrderAsync(orderId, Tenant, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Payment>>([failed, late]));
        return (failed, late, repository);
    }

    private static Task<IReadOnlyList<PaymentDto>> ListAsync(IPaymentRepository repository)
        => new GetTenantPaymentsInWindowQueryHandler(repository).HandleAsync(new GetTenantPaymentsInWindowQuery(Tenant, Moment.AddDays(-1), Moment.AddDays(1)), CancellationToken.None);

    [Fact]
    public async Task BeforeTheCredit_TheFailedAttemptIsListedBesideTheLatePayment()
    {
        var (failed, late, repository) = AFailedAttemptAndALateSettlementOfOneOrder();

        var list = await ListAsync(repository);

        Assert.Contains(list, p => p.Id == failed.Id.Value);
        Assert.Contains(list, p => p.Id == late.Id.Value);
    }

    [Fact]
    public async Task AfterTheCredit_TheFailedAttemptOfTheSameOrderLeavesTheList_AndThePaymentStays()
    {
        var (failed, late, repository) = AFailedAttemptAndALateSettlementOfOneOrder();
        late.CreditLateSettlement(Moment.AddHours(1), []);

        var list = await ListAsync(repository);

        Assert.DoesNotContain(list, p => p.Id == failed.Id.Value);
        Assert.Contains(list, p => p.Id == late.Id.Value);
    }
}
