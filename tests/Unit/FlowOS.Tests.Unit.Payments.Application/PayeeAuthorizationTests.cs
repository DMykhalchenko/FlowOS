// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// INV-PAY-040 (#9066, DEC-094 rule 1/6) — the owner of the money moves it. A hoteling practitioner's order
// carries the VENUE's TenantId while its Payee is the practitioner, and "holds this order's TenantId" used to be
// the only test the handlers applied — the venue's own admin check — so the venue could accept, record and refund
// money that ran through the practitioner's merchant credential.
//
// Three actors per command: the venue's admin (the studio), the payee (the practitioner), a third party.
public sealed class PayeeAuthorizationTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Venue = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());

    private readonly ConnectionOwner _practitioner = ConnectionOwner.Practitioner(PlatformActorId.New());
    private readonly ConnectionOwner _thirdParty = ConnectionOwner.Practitioner(PlatformActorId.New());
    private readonly ConnectionOwner _venueAdmin = ConnectionOwner.Studio(Venue);

    private readonly IPaymentRepository _payments = Substitute.For<IPaymentRepository>();
    private readonly IOrderRepository _orders = Substitute.For<IOrderRepository>();
    private readonly Order _order;
    private readonly Payment _charge;

    public PayeeAuthorizationTests()
    {
        _order = Order.Create(Venue, _practitioner, Client, "booking-9066", 25_000, "Хатха-йога", Now);
        _charge = Payment.Create(Venue, _order.Id, Client, "booking-9066", 25_000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        _charge.MarkCompleted("callback", Now);

        _payments.FindAsync(_charge.Id, Venue, Arg.Any<CancellationToken>()).Returns(_charge);
        _payments.FindOrderIdAsync(_charge.Id, Venue, Arg.Any<CancellationToken>()).Returns(_order.Id);
        _payments.TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);
        _orders.FindAsync(_order.Id, Venue, Arg.Any<CancellationToken>()).Returns(_order);
        _orders.FindBySubjectRefAsync(Venue, "booking-9066", Arg.Any<CancellationToken>()).Returns(_order);
    }

    [Fact]
    public void Order_EnsureActedOnBy_AcceptsThePayee_AndRefusesEveryoneElse()
    {
        _order.EnsureActedOnBy(_practitioner);

        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, Assert.Throws<InvalidOperationException>(() => _order.EnsureActedOnBy(_venueAdmin)).Message);
        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, Assert.Throws<InvalidOperationException>(() => _order.EnsureActedOnBy(_thirdParty)).Message);
    }

    [Fact]
    public void Order_EnsureActedOnBy_AStudiosOwnOrder_IsActedOnByThatStudioOnly()
    {
        var own = Order.Create(Venue, _venueAdmin, Client, "booking-own", 10_000, "Клас", Now);

        own.EnsureActedOnBy(_venueAdmin);
        Assert.Throws<InvalidOperationException>(() => own.EnsureActedOnBy(ConnectionOwner.Studio(TenantId.New())));
        Assert.Throws<InvalidOperationException>(() => own.EnsureActedOnBy(_practitioner));
    }

    [Fact]
    public async Task AcceptPayment_ByThePayee_Succeeds()
    {
        var pending = PendingCharge();

        await new AcceptPaymentHandler(_payments, _orders).HandleAsync(
            new AcceptPaymentCommand(Venue, _practitioner, pending.Id, "cash"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Accepted, pending.Status);
    }

    [Fact]
    public async Task AcceptPayment_ByTheVenueAdmin_IsRefused_AndNothingIsAccepted()
    {
        var pending = PendingCharge();

        await AssertRefusedAsync(new AcceptPaymentHandler(_payments, _orders).HandleAsync(
            new AcceptPaymentCommand(Venue, _venueAdmin, pending.Id, "cash"), CancellationToken.None));

        Assert.Equal(PaymentStatus.Pending, pending.Status);
        await _payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AcceptPayment_ByAThirdParty_IsRefused()
    {
        var pending = PendingCharge();

        await AssertRefusedAsync(new AcceptPaymentHandler(_payments, _orders).HandleAsync(
            new AcceptPaymentCommand(Venue, _thirdParty, pending.Id, "cash"), CancellationToken.None));
    }

    [Fact]
    public async Task RefundPayment_ByThePayee_Succeeds()
    {
        await new RefundPaymentHandler(_payments, _orders).HandleAsync(
            new RefundPaymentCommand(Venue, _practitioner, _charge.Id, "goodwill", "actor-1", "manual-ref-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.Refunded, _charge.Status);
    }

    [Fact]
    public async Task RefundPayment_ByTheVenueAdmin_IsRefused_AndTheChargeStaysCompleted()
    {
        await AssertRefusedAsync(new RefundPaymentHandler(_payments, _orders).HandleAsync(
            new RefundPaymentCommand(Venue, _venueAdmin, _charge.Id, "goodwill", "actor-1", "manual-ref-1"), CancellationToken.None));

        Assert.Equal(PaymentStatus.Completed, _charge.Status);
    }

    [Fact]
    public async Task RefundPayment_ByAThirdParty_IsRefused()
    {
        await AssertRefusedAsync(new RefundPaymentHandler(_payments, _orders).HandleAsync(
            new RefundPaymentCommand(Venue, _thirdParty, _charge.Id, "goodwill", "actor-1", "manual-ref-1"), CancellationToken.None));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettleRefund_ByTheVenueAdminOrAThirdParty_IsRefused_BeforeAnyRowOrProviderCall(bool thirdParty)
    {
        _charge.MarkRefundOwed("booking.cancelled", Now);
        var provider = Substitute.For<IRefundProvider>();
        provider.Provider.Returns(PaymentProvider.LiqPay);

        await AssertRefusedAsync(new SettleRefundHandler(_payments, _orders, new RefundProviderRegistry([provider])).HandleAsync(
            new SettleRefundCommand(Venue, thirdParty ? _thirdParty : _venueAdmin, _charge.Id, AmountKopecks: null, "host_settled"), CancellationToken.None));

        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
        await provider.DidNotReceive().RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordRefund_ByTheVenueAdminOrAThirdParty_IsRefused_BeforeTheLedgerIsRead(bool thirdParty)
    {
        await AssertRefusedAsync(new RecordRefundHandler(_payments, _orders).HandleAsync(
            new RecordRefundCommand(Venue, thirdParty ? _thirdParty : _venueAdmin, _order.Id, 1_000, "returned", "actor-1"), CancellationToken.None));

        await _payments.DidNotReceive().GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordOfflinePayment_ByTheVenueAdminOrAThirdParty_AgainstAPractitionersOrder_IsRefused_AndNothingIsAdded(bool thirdParty)
    {
        await AssertRefusedAsync(new RecordOfflinePaymentHandler(_payments, new OrderProvisioner(_orders)).HandleAsync(
            new RecordOfflinePaymentCommand(Venue, thirdParty ? _thirdParty : _venueAdmin, Client, "booking-9066", 25_000, "Хатха-йога", "cash"),
            CancellationToken.None));

        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    // #12064 — a waiver forgives the payee's money, so the venue's host and a stranger are refused like every sibling money command.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RecordComp_ByTheVenueAdminOrAThirdParty_AgainstAPractitionersOrder_IsRefused_AndNothingIsAdded(bool thirdParty)
    {
        await AssertRefusedAsync(new RecordCompHandler(_payments, new OrderProvisioner(_orders)).HandleAsync(
            new RecordCompCommand(Venue, thirdParty ? _thirdParty : _venueAdmin, Client, "booking-9066", 25_000, "Хатха-йога"),
            CancellationToken.None));

        await _payments.DidNotReceive().AddAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RecordComp_ByThePayee_WaivesTheOrder()
    {
        _payments.TrySaveChangesAsync(Arg.Any<Payment>(), Arg.Any<CancellationToken>()).Returns(true);

        await new RecordCompHandler(_payments, new OrderProvisioner(_orders)).HandleAsync(
            new RecordCompCommand(Venue, _practitioner, Client, "booking-9066", 25_000, "Хатха-йога"), CancellationToken.None);

        await _payments.Received(1).AddAsync(Arg.Is<Payment>(p => p.OrderId == _order.Id && p.Kind == SettlementKind.Comp), Arg.Any<CancellationToken>());
    }

    // #12064 — whether a refund through the payee's rail was made is the payee's to say: the venue's host and a stranger move neither row.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResolveUnconfirmedRefund_ByTheVenueAdminOrAThirdParty_IsRefused_AndNeitherRowMoves(bool thirdParty)
    {
        var attempt = UnconfirmedRefundAttempt();

        await AssertRefusedAsync(ResolveUnconfirmed().HandleAsync(
            new ResolveUnconfirmedRefundCommand(Venue, thirdParty ? _thirdParty : _venueAdmin, attempt.Id, RefundMade: true, "actor-1"), CancellationToken.None));

        Assert.Equal(PaymentStatus.Pending, attempt.Status);
        Assert.NotNull(attempt.RefundUnconfirmedAt);
        Assert.Equal(PaymentStatus.RefundOwed, _charge.Status);
        await _payments.DidNotReceive().TrySaveConcurrentlyAsync(Arg.Any<IReadOnlyCollection<Payment>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ResolveUnconfirmedRefund_ByThePayee_RecordsTheChoice()
    {
        var attempt = UnconfirmedRefundAttempt();
        _payments.TrySaveConcurrentlyAsync(Arg.Any<IReadOnlyCollection<Payment>>(), Arg.Any<CancellationToken>()).Returns(true);

        await ResolveUnconfirmed().HandleAsync(
            new ResolveUnconfirmedRefundCommand(Venue, _practitioner, attempt.Id, RefundMade: false, "actor-1"), CancellationToken.None);

        Assert.Equal(PaymentStatus.RefundFailed, attempt.Status);
    }

    private Payment UnconfirmedRefundAttempt()
    {
        _charge.MarkRefundOwed("booking.cancelled", Now);
        var attempt = Payment.CreateRefundAttempt(Venue, _order.Id, _charge, 25_000, "booking-9066:refund:a", "host_settled", Now);
        attempt.MarkRefundUnconfirmed(Now.AddHours(25));
        _payments.FindAsync(attempt.Id, Venue, Arg.Any<CancellationToken>()).Returns(attempt);
        return attempt;
    }

    private ResolveUnconfirmedRefundHandler ResolveUnconfirmed() =>
        new(_payments, _orders, new FixedClock(Now.AddHours(30)), Microsoft.Extensions.Logging.Abstractions.NullLogger<ResolveUnconfirmedRefundHandler>.Instance);

    private Payment PendingCharge()
    {
        var pending = Payment.Create(Venue, _order.Id, Client, "booking-9066-pending", 25_000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        _payments.FindAsync(pending.Id, Venue, Arg.Any<CancellationToken>()).Returns(pending);
        return pending;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static async Task AssertRefusedAsync(Task action)
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => action);
        Assert.Equal(DomainErrorCodes.Payment.ActorNotPayee, ex.Message);
    }
}
