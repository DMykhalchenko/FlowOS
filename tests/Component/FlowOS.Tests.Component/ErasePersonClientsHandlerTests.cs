// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;
using FlowOS.Web.Privacy;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-303 item 2 (#7556): an executed deletion erases the person's clients in EVERY space, with the payer records billed under the account.
public sealed class ErasePersonClientsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (ErasePersonClientsHandler Handler, IClientRepository Clients, IOrderRepository Orders, IPaymentRepository Payments)
        Build(PlatformActorId actor, IReadOnlyList<Client> linked, PaymentClientId billedUnder, Order order, Payment payment,
              IReadOnlyList<Client>? guarded = null, IReadOnlyList<Membership>? owned = null, IReadOnlyList<Client>? others = null,
              IReadOnlyList<Membership>? sharedWithThem = null)
    {
        var clients = Substitute.For<IClientRepository>();
        clients.GetByLinkedActorAcrossTenantsAsync(actor, Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Client>>([.. linked.Where(c => !c.IsErased)]));
        clients.GetByGuardianAcrossTenantsAsync(actor, Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Client>>([.. (guarded ?? []).Where(c => !c.IsErased)]));
        foreach (var c in linked.Concat(guarded ?? []).Concat(others ?? []))
            clients.FindAsync(c.Id, c.TenantId, Arg.Any<CancellationToken>()).Returns(c);
        var memberships = Substitute.For<IMembershipRepository>();
        memberships.GetByClientsAcrossTenantsAsync(Arg.Any<IReadOnlyCollection<MembershipClientId>>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Membership>>(
                [.. (owned ?? []).Where(m => call.Arg<IReadOnlyCollection<MembershipClientId>>().Contains(m.ClientId))]));
        memberships.GetSharedAcrossTenantsAsync(Arg.Any<IReadOnlyCollection<MembershipClientId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(sharedWithThem ?? []));

        var methods = Substitute.For<IStoredPaymentMethodRepository>();
        methods.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<StoredPaymentMethod>>([]));
        var orders = Substitute.For<IOrderRepository>();
        orders.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Order>>(call.Arg<PaymentClientId>() == billedUnder ? [order] : []));
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByClientAsync(Arg.Any<PaymentClientId>(), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult<IReadOnlyList<Payment>>(call.Arg<PaymentClientId>() == billedUnder ? [payment] : []));

        var resolver = new PaymentPayerResolver(clients);
        var handler = new ErasePersonClientsHandler(
            clients, memberships, resolver,
            new EraseStoredPaymentTokensHandler(methods),
            new ErasePaymentRecordsForClientHandler(orders, payments, Substitute.For<IDiscountCouponRepository>(), new FixedClock()),
            new EraseClientDataHandler(clients, new FixedClock()));
        return (handler, clients, orders, payments);
    }

    [Fact]
    public async Task EveryClientOfTheAccount_InEverySpace_IsErased_AndTheLedgerBilledUnderTheAccountIsAnonymised()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var spaceA = TenantId.New();
        var spaceB = TenantId.New();
        var inA = Client.CreateLinked(spaceA, actor, "ann@example.com", "Ann Teststudent");
        var inB = Client.CreateLinked(spaceB, actor, "ann@example.com", "Ann Teststudent");
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(spaceA, ConnectionOwner.Studio(spaceA), payer, "booking-7556", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(spaceA, order.Id, payer, "order-7556", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [inA, inB], payer, order, payment);

        var erased = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(2, erased);
        Assert.True(inA.IsErased);
        Assert.True(inB.IsErased);
        Assert.Null(inA.LinkedActorId);
        Assert.Equal(string.Empty, order.Description);
        Assert.Null(payment.ClientDisplayName);
    }

    [Fact]
    public async Task TheLedgerTheHostRecordedUnderTheClientId_IsAnonymisedToo_ThoughTheClientIsLinkedToTheAccount()
    {
        // #12067 — the host's desk, comp and pay-link paths bill ForCrmClient whatever the link, so the erase looks under both ids.
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var client = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var hostRecorded = PaymentClientId.ForCrmClient(client.Id.Value);
        var order = Order.Create(space, ConnectionOwner.Studio(space), hostRecorded, "booking-12067", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, hostRecorded, "order-12067", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [client], hostRecorded, order, payment);

        await handler.HandleAsync(actor, CancellationToken.None);

        Assert.True(client.IsErased);
        Assert.Equal(string.Empty, order.Description);
        Assert.Null(payment.ClientDisplayName);
    }

    [Fact]
    public async Task TheChildrenThePersonAdded_AreErasedWithThem_AndNobodyTheSpaceAdded()
    {
        // #13852 — one child marked with the person (already off the membership), one only on the membership (added before the mark), one who since got an account.
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var parent = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var removed = Client.Create(space, "Removed", string.Empty, gdprConsentGiven: true, lastNameOptional: true, guardian: actor);
        var earlier = Client.Create(space, "Earlier", string.Empty, gdprConsentGiven: true, lastNameOptional: true);
        var grown = Client.CreateLinked(space, PlatformActorId.New(), "grown@example.com", "Grown Teststudent");
        var byTheSpace = Client.Create(space, "Space", string.Empty, gdprConsentGiven: true, lastNameOptional: true);
        var membership = Membership.Create(space, new MembershipClientId(parent.Id.Value), "Family", 8, Now, Now.AddDays(30), seats: 4, allowsChildren: true);
        membership.AddMember(new MembershipClientId(earlier.Id.Value), isChild: true, Now);
        membership.AddMember(new MembershipClientId(grown.Id.Value), isChild: true, Now);
        membership.AddMember(new MembershipClientId(byTheSpace.Id.Value), isChild: false, Now);
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(space, ConnectionOwner.Studio(space), payer, "booking-13852", 10000, "Йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, payer, "order-13852", 10000, "Йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [parent], payer, order, payment, guarded: [removed], owned: [membership], others: [earlier, grown, byTheSpace]);

        var erased = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(3, erased);
        Assert.True(parent.IsErased);
        Assert.True(removed.IsErased);
        Assert.True(earlier.IsErased);
        Assert.False(grown.IsErased);
        Assert.False(byTheSpace.IsErased);
    }

    [Fact]
    public async Task AChildOnAMembershipThePersonOnlySharesIn_IsNotTheirs_AndStays()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var member = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var owner = Client.CreateLinked(space, PlatformActorId.New(), "owner@example.com", "Owner Teststudent");
        var child = Client.Create(space, "Child", string.Empty, gdprConsentGiven: true, lastNameOptional: true);
        var membership = Membership.Create(space, new MembershipClientId(owner.Id.Value), "Family", 8, Now, Now.AddDays(30), seats: 4, allowsChildren: true);
        membership.AddMember(new MembershipClientId(member.Id.Value), isChild: false, Now);
        membership.AddMember(new MembershipClientId(child.Id.Value), isChild: true, Now);
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(space, ConnectionOwner.Studio(space), payer, "booking-13852-m", 10000, "Йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, payer, "order-13852-m", 10000, "Йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [member], payer, order, payment, others: [owner, child], sharedWithThem: [membership]);

        var erased = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(1, erased);
        Assert.False(child.IsErased);
    }

    [Fact]
    public async Task ARedelivery_FindsNothingLeft_AndChangesNothing()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var space = TenantId.New();
        var client = Client.CreateLinked(space, actor, "ann@example.com", "Ann Teststudent");
        var payer = PaymentClientId.ForPlatformActor(actor);
        var order = Order.Create(space, ConnectionOwner.Studio(space), payer, "booking-7556-r", 10000, "Хатха-йога", Now, "Ann Teststudent");
        var payment = Payment.Create(space, order.Id, payer, "order-7556-r", 10000, "Хатха-йога", clientDisplayName: "Ann Teststudent");
        var (handler, _, _, _) = Build(actor, [client], payer, order, payment);

        await handler.HandleAsync(actor, CancellationToken.None);
        var again = await handler.HandleAsync(actor, CancellationToken.None);

        Assert.Equal(0, again);
        Assert.True(client.IsErased);
    }
}
