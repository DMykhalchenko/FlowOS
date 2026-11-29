// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11682 — a cash payment of 1 200 ₴ with 500 ₴ recorded as returned became owed back, and every screen showed 1 200 ₴ «повернути» while the press returned 700 ₴: PaymentDto carried
// no returned sum. The figure a screen shows for a payment owed back is what is still to go back; for any other row it is the payment's own amount.
public sealed class PaymentDtoReturnedSumTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);

    private static (Payment Charge, Payment Returned) OwedAfterAPartReturned(OrderId order, long returnedKopecks)
    {
        var charge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 120000, "Class", SettlementKind.Cash);
        charge.Accept("cash", Now);
        var returned = Payment.CreateRecordedRefund(Tenant, order, charge, returnedKopecks, $"{charge.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", Now);
        charge.MarkRefundOwed("booking.cancelled", Now);
        return (charge, returned);
    }

    [Fact]
    public async Task APaymentOwedBackAfterAPartWentBack_ShowsWhatIsStillToReturn()
    {
        var order = OrderId.New();
        var (charge, returned) = OwedAfterAPartReturned(order, 50000);
        var repository = new SeedablePaymentRepository();
        repository.Seed(charge);
        repository.Seed(returned);

        var dto = await PaymentDto.FromAsync(charge, repository, CancellationToken.None);

        Assert.Equal(50000, dto.ReturnedKopecks);
        Assert.Equal(120000, dto.AmountKopecks);
        Assert.Equal(70000, dto.FigureKopecks);
    }

    [Fact]
    public async Task APaymentNothingWentBackFrom_ShowsItsWholeAmount()
    {
        var order = OrderId.New();
        var charge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 120000, "Class", SettlementKind.Cash);
        charge.Accept("cash", Now);
        charge.MarkRefundOwed("booking.cancelled", Now);
        var repository = new SeedablePaymentRepository();
        repository.Seed(charge);

        var dto = await PaymentDto.FromAsync(charge, repository, CancellationToken.None);

        Assert.Equal(120000, dto.FigureKopecks);
    }

    // The control: a settled payment is not owed back, so the sum on its row is its own amount and no read of the order is made.
    [Fact]
    public async Task ASettledPayment_ShowsItsOwnAmount_WhateverWentBackFromIt()
    {
        var order = OrderId.New();
        var charge = Payment.Create(Tenant, order, Client, $"order-{Guid.NewGuid():N}", 120000, "Class", SettlementKind.Cash);
        charge.Accept("cash", Now);
        var returned = Payment.CreateRecordedRefund(Tenant, order, charge, 50000, $"{charge.ProviderOrderRef}:refund:earlier", "host_recorded", "host-1", Now);
        var repository = new SeedablePaymentRepository();
        repository.Seed(charge);
        repository.Seed(returned);

        var dto = await PaymentDto.FromAsync(charge, repository, CancellationToken.None);

        Assert.Equal(0, dto.ReturnedKopecks);
        Assert.Equal(120000, dto.FigureKopecks);
    }

    [Fact]
    public async Task TheFeedCellsOwnQuery_CarriesTheReturnedSumOfAnOwedPayment()
    {
        var order = OrderId.New();
        var (charge, returned) = OwedAfterAPartReturned(order, 50000);
        var repository = new SeedablePaymentRepository();
        repository.Seed(charge);
        repository.Seed(returned);

        // The aggregate stamps CreatedAt from the real clock, so the window is open at both ends: a window around a fixed instant passed only on the days near it (#11762).
        var result = await new GetTenantPaymentsInWindowQueryHandler(repository).HandleAsync(
            new GetTenantPaymentsInWindowQuery(Tenant, DateTimeOffset.MinValue, DateTimeOffset.MaxValue), CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal(70000, row.FigureKopecks);
    }
}
