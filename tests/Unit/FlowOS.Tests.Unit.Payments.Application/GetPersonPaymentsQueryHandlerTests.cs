// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11061 — what a student sees of their own payments: only money that moved, a refund folded into the charge it reverses, newest first.
public sealed class GetPersonPaymentsQueryHandlerTests
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Studio = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly PlatformActorId Person = PlatformActorId.New();

    private static Payment Completed(OrderId order, long amount, int hoursAfterAnchor, PaymentProvider provider = PaymentProvider.LiqPay)
    {
        var p = Payment.Create(Studio, order, Client, $"ref-{Guid.NewGuid():N}", amount, "Вечірня віньяса", provider: provider);
        p.MarkCompleted("callback", Anchor.AddHours(hoursAfterAnchor));
        return p;
    }

    private static PersonSettlement Settlement(Payment p) => new(p, ConnectionOwnerKind.Studio, Studio.Value);

    private static async Task<IReadOnlyList<PersonPaymentDto>> ReadAsync(params Payment[] rows)
    {
        var repository = Substitute.For<IPaymentRepository>();
        repository.GetByPersonAsync(Person.Value, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(rows.Select(Settlement).ToList());
        return await new GetPersonPaymentsQueryHandler(repository)
            .HandleAsync(new GetPersonPaymentsQuery(Person, [Guid.NewGuid()]), CancellationToken.None);
    }

    // #11072 — the card digits the payment holds reach the student's read; a payment without them reads null.
    [Fact]
    public async Task TheCardDigitsOfASettledPayment_ReachTheDto_AndAnotherReadsNone()
    {
        var withDigits = Completed(OrderId.New(), 35_000, 1);
        withDigits.RecordCardLastDigits("4417");
        var without = Completed(OrderId.New(), 20_000, 2);

        var rows = await ReadAsync(withDigits, without);

        Assert.Equal("4417", rows.Single(r => r.AmountKopecks == 35_000).CardLastDigits);
        Assert.Null(rows.Single(r => r.AmountKopecks == 20_000).CardLastDigits);
    }

    [Fact]
    public async Task ASettledChargeAndAnAcceptedCash_ArePaid()
    {
        var cash = Payment.Create(Studio, OrderId.New(), Client, "cash-1", 30_000, "Yin", kind: SettlementKind.Cash);
        cash.Accept("cash", Anchor.AddHours(2));

        var rows = await ReadAsync(Completed(OrderId.New(), 35_000, 1), cash);

        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => Assert.Equal(PersonPaymentStatus.Paid, r.Status));
    }

    [Fact]
    public async Task ARefundedCharge_IsRefunded_AndCarriesWhenAndWhy()
    {
        var charge = Completed(OrderId.New(), 30_000, 1);
        charge.MarkRefunded("booking.cancelled", Anchor.AddDays(1));

        var row = Assert.Single(await ReadAsync(charge));

        Assert.Equal(PersonPaymentStatus.Refunded, row.Status);
        Assert.Equal(Anchor.AddDays(1), row.RefundedAtUtc);
        Assert.Equal("booking.cancelled", row.RefundReason);
    }

    [Fact]
    public async Task AChargeThatIsOwedBack_IsBeingRefunded()
    {
        var charge = Completed(OrderId.New(), 40_000, 1);
        charge.MarkRefundOwed("booking.cancelled", Anchor.AddDays(1));

        Assert.Equal(PersonPaymentStatus.BeingRefunded, Assert.Single(await ReadAsync(charge)).Status);
    }

    [Fact]
    public async Task AChargeWithARefundInFlightOnItsOrder_IsBeingRefunded_AndTheRefundRowIsNotListed()
    {
        var order = OrderId.New();
        var charge = Completed(order, 40_000, 1);
        var attempt = Payment.CreateRefundAttempt(Studio, order, charge, 40_000, $"refund-{Guid.NewGuid():N}", "booking.cancelled", Anchor.AddDays(1));

        var row = Assert.Single(await ReadAsync(charge, attempt));

        Assert.Equal(PersonPaymentStatus.BeingRefunded, row.Status);
        Assert.Equal(charge.Id.Value, row.PaymentId);
    }

    [Fact]
    public async Task ARefundInFlightOnAnotherOrder_DoesNotTouchThisChargesStatus()
    {
        var charge = Completed(OrderId.New(), 40_000, 1);
        var otherOrder = OrderId.New();
        var other = Completed(otherOrder, 20_000, 2);
        var attempt = Payment.CreateRefundAttempt(Studio, otherOrder, other, 20_000, $"refund-{Guid.NewGuid():N}", "booking.cancelled", Anchor.AddDays(1));

        var rows = await ReadAsync(charge, other, attempt);

        Assert.Equal(PersonPaymentStatus.Paid, rows.Single(r => r.PaymentId == charge.Id.Value).Status);
        Assert.Equal(PersonPaymentStatus.BeingRefunded, rows.Single(r => r.PaymentId == other.Id.Value).Status);
    }

    // The shape layer 8d of the client merge produces: one booking, two settled payments, the later one owed back. The refund attempt names the charge it reverses, so the other,
    // untouched payment of the same order stays paid.
    [Fact]
    public async Task TwoChargesOnOneOrder_APendingRefundOfTheSecond_MarksOnlyTheSecond()
    {
        var order = OrderId.New();
        var first = Completed(order, 35_000, 1);
        var second = Completed(order, 35_000, 5);
        var attempt = Payment.CreateRefundAttempt(Studio, order, second, 35_000, $"refund-{Guid.NewGuid():N}", "booking.cancelled", Anchor.AddDays(1));

        var rows = await ReadAsync(first, second, attempt);

        Assert.Equal(PersonPaymentStatus.Paid, rows.Single(r => r.PaymentId == first.Id.Value).Status);
        Assert.Equal(PersonPaymentStatus.BeingRefunded, rows.Single(r => r.PaymentId == second.Id.Value).Status);
    }

    [Fact]
    public async Task AnAttemptThatMovedNoMoney_IsNotAPayment()
    {
        var pending = Payment.Create(Studio, OrderId.New(), Client, "pending-1", 35_000, "Вечірня віньяса", provider: PaymentProvider.Monobank);
        var failed = Payment.Create(Studio, OrderId.New(), Client, "failed-1", 35_000, "Вечірня віньяса", provider: PaymentProvider.LiqPay);
        failed.MarkFailed("card_limit", "limit", Anchor);

        Assert.Empty(await ReadAsync(pending, failed));
    }

    [Fact]
    public async Task ARowComesNewestFirst_ByWhenTheMoneyMoved()
    {
        var oldest = Completed(OrderId.New(), 10_000, 1);
        var newest = Completed(OrderId.New(), 20_000, 30);
        var middle = Completed(OrderId.New(), 30_000, 10);

        var rows = await ReadAsync(oldest, newest, middle);

        Assert.Equal([newest.Id.Value, middle.Id.Value, oldest.Id.Value], rows.Select(r => r.PaymentId));
    }

    [Fact]
    public async Task ThePersonsOwnIdAndTheirClientIds_AreWhatTheRepositoryIsAskedFor()
    {
        var repository = Substitute.For<IPaymentRepository>();
        repository.GetByPersonAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns([]);
        var clients = new[] { Guid.NewGuid(), Guid.NewGuid() };

        await new GetPersonPaymentsQueryHandler(repository).HandleAsync(new GetPersonPaymentsQuery(Person, clients), CancellationToken.None);

        await repository.Received(1).GetByPersonAsync(Person.Value, Arg.Is<IReadOnlyCollection<Guid>>(c => c.SequenceEqual(clients)), Arg.Any<CancellationToken>());
    }
}
