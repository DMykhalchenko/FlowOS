using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3736 — the membership-purchase twin of OrderOnBookingConfirmedHandlerTests, and it follows that suite's
// one non-negotiable rule: the payload is produced by SERIALIZING THE REAL MembershipPurchaseRequested
// EVENT, never by hand-writing the JSON this handler happens to expect. A fixture shaped to its own decoder
// proves nothing — it stays green through a rename or a re-shaped value object that breaks the live drain,
// which is exactly the class of defect an outbox consumer fails at silently.
public sealed class OrderOnMembershipPurchaseRequestedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _clientId = Guid.NewGuid();

    [Fact]
    public async Task RequestedPurchase_ProvisionsAnOrderForTheSnapshottedPrice_DescribedByThePlanName()
    {
        var orders = OrderRepository();
        var purchase = Purchase("Безліміт на місяць", priceKopecks: 180000);

        await Handler(orders).HandleAsync(Message(purchase), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(180000, order.AmountDueKopecks);
        Assert.Equal("Безліміт на місяць", order.Description);
        Assert.Equal(MembershipPurchaseOrderId.For(purchase.Id.Value), order.CurrentSubjectRef);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #9172 — a drain batch shares this scope: a failed save abandons the unit (lock released, unsaved order dropped) before it fails.
    [Fact]
    public async Task AFailedSave_AbandonsTheUnitOfWork_AndStillFails()
    {
        var orders = OrderRepository();
        orders.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("save failed")));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler(orders).HandleAsync(Message(Purchase("Абонемент", 50000)), CancellationToken.None));

        await orders.Received(1).AbandonUnitOfWorkAsync();
    }

    // There is deliberately NO free-plan test here, and the absence is the finding. The first draft of this
    // suite asserted the #3656 zero-debt tombstone the booking side needs — and it failed, because
    // MembershipPlan.EnsureSellable refuses priceKopecks <= 0 (membership.plan_price_invalid) and names
    // this very chain while doing it: an amount of zero has no checkout to complete. A purchase cannot
    // carry a non-positive price, so the branch does not exist to test. Asserting it anyway would have
    // meant writing a handler branch for a state the domain forbids.
    [Fact]
    public async Task AFreePlanCannotBePurchasedAtAll_SoNoZeroDebtBranchExists()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => MembershipPlan.Create(_tenant, "Пробний місяць", 8, isUnlimited: false, validityDays: 30, priceKopecks: 0));

        Assert.Equal("membership.plan_price_invalid", error.Message);
    }

    // Outbox delivery is at-least-once (ADR-0015), so this handler WILL see the same request twice. A
    // replay must not write a second debt and must not restate the first — what was owed was fixed when
    // the obligation arose.
    [Fact]
    public async Task Replay_LeavesTheExistingOrderExactlyAsItStands()
    {
        var purchase = Purchase("Безліміт на місяць", priceKopecks: 180000);
        var subjectRef = MembershipPurchaseOrderId.For(purchase.Id.Value);
        var existing = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), subjectRef, 180000, "Безліміт на місяць", DateTimeOffset.UtcNow);

        var orders = OrderRepository();
        orders.FindBySubjectRefAsync(_tenant, subjectRef, Arg.Any<CancellationToken>()).Returns(existing);

        await Handler(orders).HandleAsync(Message(purchase), CancellationToken.None);

        Assert.Equal(180000, existing.AmountDueKopecks);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    // DEC-032 — the order and any settlement against it must be filed under the SAME person, and it must be
    // the same person the class-booking flow bills, or the two flows disagree about who a client is.
    [Fact]
    public async Task ClientWithAPlatformIdentity_IsBilledAsThatActor()
    {
        var actorId = Guid.NewGuid();
        var orders = OrderRepository();

        await Handler(orders, LinkedClient(actorId)).HandleAsync(Message(Purchase("Абонемент", 50000)), CancellationToken.None);

        Assert.Equal(actorId, Captured(orders).ClientId.Value);
    }

    [Fact]
    public async Task UnlinkedWalkIn_IsBilledUnderTheirCrmId()
    {
        var orders = OrderRepository();

        await Handler(orders).HandleAsync(Message(Purchase("Абонемент", 50000)), CancellationToken.None);

        Assert.Equal(_clientId, Captured(orders).ClientId.Value);
    }

    // The snapshot is the whole reason MembershipPurchase copies the plan's terms instead of joining to it:
    // a plan repriced or withdrawn between the click and this drain must not change what the client was
    // offered. The control is that the handler charges 180000 in the test above from the SAME plan object —
    // so a change that made the handler stop reading the payload at all would fail that one, not pass this.
    [Fact]
    public async Task PlanRepricedAfterTheRequest_IsIgnored_TheOfferedPriceIsCharged()
    {
        var plan = MembershipPlan.Create(_tenant, "Безліміт на місяць", 0, isUnlimited: true, validityDays: 30, priceKopecks: 180000);
        var purchase = MembershipPurchase.Request(plan, new MembershipClientId(_clientId), DateTimeOffset.UtcNow);
        var message = Message(purchase);

        plan.UpdateDetails("Безліміт на місяць", 0, isUnlimited: true, validityDays: 30, priceKopecks: 999000, coversIndividualSessions: false);

        var orders = OrderRepository();
        await Handler(orders).HandleAsync(message, CancellationToken.None);

        Assert.Equal(180000, Captured(orders).AmountDueKopecks);
    }

    private OutboxMessage Message(MembershipPurchase purchase) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Memberships.Domain.Events.MembershipPurchaseRequested",
            JsonSerializer.Serialize(purchase.DomainEvents.OfType<MembershipPurchaseRequested>().Single()),
            DateTimeOffset.UtcNow);

    private MembershipPurchase Purchase(string planName, long priceKopecks)
    {
        var plan = MembershipPlan.Create(_tenant, planName, 8, isUnlimited: false, validityDays: 30, priceKopecks);
        return MembershipPurchase.Request(plan, new MembershipClientId(_clientId), DateTimeOffset.UtcNow);
    }

    private OrderOnMembershipPurchaseRequestedHandler Handler(IOrderRepository orders, Client? client = null)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(client);

        return new OrderOnMembershipPurchaseRequestedHandler(
            orders, new OrderProvisioner(orders), new PaymentPayerResolver(clients), clients,
            NullLogger<OrderOnMembershipPurchaseRequestedHandler>.Instance);
    }

    private static IOrderRepository OrderRepository()
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((Order?)null);
        return orders;
    }

    private static Order Captured(IOrderRepository orders) =>
        (Order)orders.ReceivedCalls()
            .First(c => c.GetMethodInfo().Name == nameof(IOrderRepository.AddAsync))
            .GetArguments()[0]!;

    private Client LinkedClient(Guid actorId)
    {
        var client = Client.Create(_tenant, "Marta", "Doroshenko", "m@example.com", gdprConsentGiven: true);
        client.Link(new PlatformActorId(actorId));
        return client;
    }

    // #5739 — same reasoning as the booking-confirmed twin: a membership purchase's order can also have
    // no settlement row at all until a checkout is attempted, so it must carry the client's name itself.
    [Fact]
    public async Task ProvisionsAnOrder_CarryingTheCrmClientsDisplayName()
    {
        var orders = OrderRepository();
        var purchase = Purchase("Безліміт на місяць", priceKopecks: 180000);
        var client = Client.Create(_tenant, "Оксана", "Ткаченко", "o@example.com", gdprConsentGiven: true);

        await Handler(orders, client).HandleAsync(Message(purchase), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }
}
