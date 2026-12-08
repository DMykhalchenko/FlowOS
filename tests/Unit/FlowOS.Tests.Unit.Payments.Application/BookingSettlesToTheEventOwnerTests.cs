// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #4544 / DEC-094 rule 1 — the owner of the event takes the payment, not the venue. Until this, every
// payment read and write resolved by the slot's TenantId unconditionally, so a practitioner teaching in
// someone else's studio was paid into that studio's merchant account by construction.
//
// What these tests assert is the ROUTING, in the two places it can diverge and cause real damage: the
// key a charge is signed with, and the account a refund is sent back through. A charge signed with one
// party's credential and reversed through another's does not merely go to the wrong place — it fails at
// the provider, leaving a student out of pocket with FlowOS's records saying they were refunded.
public sealed class BookingSettlesToTheEventOwnerTests
{
    private static readonly TenantId Venue = TenantId.New();
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.NewGuid());
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    [Fact]
    public async Task Checkout_SignsWithThePractitionersCredential_WhenThePractitionerOwnsTheClass()
    {
        var orders = new SeededOrders();
        var practitioner = ConnectionOwner.Practitioner(Teacher);
        orders.Seed(Order.Create(Venue, practitioner, Client, "booking-1", 25_000, "Хатха-йога", DateTimeOffset.UtcNow));

        var resolver = new RecordingCredentialResolver();
        await NewCheckoutHandler(orders, resolver).HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                Venue, ConnectionOwner.Studio(Venue), Client, "booking-1", 25_000, "Хатха-йога", "https://cb", "https://ret"),
            CancellationToken.None);

        // The command's own payee says the venue — deliberately, because the caller that opens a checkout
        // is not always the one that decided who is owed. The ORDER wins, so who is paid cannot be
        // changed by whichever surface happens to open the checkout.
        Assert.Equal(practitioner, resolver.LastOwner);
    }

    [Fact]
    public async Task Checkout_StillSignsWithTheStudiosCredential_ForAStudioOwnedClass()
    {
        var orders = new SeededOrders();
        var venue = ConnectionOwner.Studio(Venue);
        orders.Seed(Order.Create(Venue, venue, Client, "booking-2", 25_000, "Хатха-йога", DateTimeOffset.UtcNow));

        var resolver = new RecordingCredentialResolver();
        await NewCheckoutHandler(orders, resolver).HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                Venue, venue, Client, "booking-2", 25_000, "Хатха-йога", "https://cb", "https://ret"),
            CancellationToken.None);

        // The control: every slot that existed before #4543 is studio-owned, so this is the routing of
        // every order already in the database, unchanged. Without it the test above would also pass on a
        // handler that simply always resolved the practitioner.
        Assert.Equal(venue, resolver.LastOwner);
    }

    [Fact]
    public async Task Checkout_ProvisionsTheOrderWithTheCommandsPayee_WhenNoOrderExistsYet()
    {
        var orders = new SeededOrders();
        var practitioner = ConnectionOwner.Practitioner(Teacher);

        await NewCheckoutHandler(orders, new RecordingCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(
                Venue, practitioner, Client, "booking-3", 25_000, "Хатха-йога", "https://cb", "https://ret"),
            CancellationToken.None);

        // The outbox handler that normally provisions the order may still be draining when a student
        // presses Pay; the checkout must not fall back to the venue in that window.
        var order = await orders.FindBySubjectRefAsync(Venue, "booking-3", CancellationToken.None);
        Assert.Equal(practitioner, order!.Payee);
    }

    // #5884 — the monobank mirror of the three checkout tests above. That rail dropped the payee, so an
    // order it was first to provision was pinned to the venue and the invoice minted on the venue's token.
    [Fact]
    public async Task MonobankCheckout_MintsWithThePractitionersCredential_WhenThePractitionerOwnsTheClass()
    {
        var orders = new SeededOrders();
        var practitioner = ConnectionOwner.Practitioner(Teacher);
        orders.Seed(Order.Create(Venue, practitioner, Client, "booking-5", 25_000, "Хатха-йога", DateTimeOffset.UtcNow));

        var resolver = new RecordingCredentialResolver();
        await NewMonobankHandler(orders, resolver).HandleAsync(
            new CreateMonobankInvoiceCommand(
                Venue, Client, "booking-5", 25_000, "Хатха-йога", "https://wh", "https://ret",
                Payee: ConnectionOwner.Studio(Venue)),
            CancellationToken.None);

        Assert.Equal(practitioner, resolver.LastOwner);
    }

    [Fact]
    public async Task MonobankCheckout_ProvisionsTheOrderWithTheCommandsPayee_WhenNoOrderExistsYet()
    {
        var orders = new SeededOrders();
        var practitioner = ConnectionOwner.Practitioner(Teacher);
        var resolver = new RecordingCredentialResolver();

        await NewMonobankHandler(orders, resolver).HandleAsync(
            new CreateMonobankInvoiceCommand(
                Venue, Client, "booking-6", 25_000, "Хатха-йога", "https://wh", "https://ret", Payee: practitioner),
            CancellationToken.None);

        var order = await orders.FindBySubjectRefAsync(Venue, "booking-6", CancellationToken.None);
        Assert.Equal(practitioner, order!.Payee);
        Assert.Equal(practitioner, resolver.LastOwner);
    }

    // The control: the tenant-admin charge endpoint names no payee, and its order is the venue's.
    [Fact]
    public async Task MonobankCheckout_ProvisionsTheOrderToTheVenue_WhenNoPayeeIsNamed()
    {
        var orders = new SeededOrders();

        await NewMonobankHandler(orders, new RecordingCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Venue, Client, "charge-7", 25_000, "Абонемент", "https://wh", "https://ret"),
            CancellationToken.None);

        var order = await orders.FindBySubjectRefAsync(Venue, "charge-7", CancellationToken.None);
        Assert.Equal(ConnectionOwner.Studio(Venue), order!.Payee);
    }

    // The reported path end to end: the practitioner has only monobank, the venue has nothing, and the
    // student pays before the order is provisioned. Before #5884 the rail was picked from the practitioner's
    // connections and the invoice then asked for the venue's — `payment.provider_not_connected`.
    [Fact]
    public async Task OnlineCheckout_OnMonobank_SettlesToThePractitioner_WhenNoOrderExistsYet()
    {
        var orders = new SeededOrders();
        var practitioner = ConnectionOwner.Practitioner(Teacher);
        var connections = new OnlineCheckoutConnectionRepository();
        connections.SeedConnected(practitioner, PaymentProvider.Monobank);
        var resolver = new OnlineCheckoutCredentialResolver(connections);
        var payments = new SeededPayments();

        var result = await new GenerateOnlineCheckoutHandler(
            connections,
            new GenerateLiqPayCheckoutHandler(
                payments, new OrderProvisioner(orders), new PassThroughSignature(), resolver,
                new OnlineCheckoutAlwaysProEntitlement(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance),
            new CreateMonobankInvoiceHandler(payments, new OrderProvisioner(orders), new FakeMonobankApiClient(), resolver, connections,
                new OnlineCheckoutAlwaysProEntitlement()))
            .HandleAsync(
                new GenerateOnlineCheckoutCommand(
                    Venue, practitioner, Client, "booking-8", 25_000, "Хатха-йога",
                    "https://cb", "https://wh", "https://ret"),
                CancellationToken.None);

        Assert.Equal(PaymentProvider.Monobank, result.Provider);
        var order = await orders.FindBySubjectRefAsync(Venue, "booking-8", CancellationToken.None);
        Assert.Equal(practitioner, order!.Payee);
    }

    [Fact]
    public async Task Refund_GoesBackThroughTheRailTheChargeRanThrough()
    {
        var practitioner = ConnectionOwner.Practitioner(Teacher);
        var order = Order.Create(Venue, practitioner, Client, "booking-4", 25_000, "Хатха-йога", DateTimeOffset.UtcNow);

        var payments = new SeededPayments();
        var charge = Payment.Create(Venue, order.Id, Client, "booking-4", 25_000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", DateTimeOffset.UtcNow);
        charge.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
        await payments.AddAsync(charge, CancellationToken.None);

        var orders = Substitute.For<IOrderRepository>();
        orders.FindAsync(order.Id, Venue, Arg.Any<CancellationToken>()).Returns(order);

        var provider = Substitute.For<IRefundProvider>();
        provider.Provider.Returns(PaymentProvider.LiqPay); // #5054 — the registry resolves by rail
        provider.RefundAsync(Arg.Any<RefundReference>(), Arg.Any<long>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));

        await new SettleRefundHandler(payments, orders, new RefundProviderRegistry([provider])).HandleAsync(
            new SettleRefundCommand(Venue, practitioner, charge.Id, AmountKopecks: null, "host_settled"), CancellationToken.None);

        await provider.Received(1).RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == practitioner && r.ChargeOrderRef == charge.ProviderOrderRef),
            25_000, Arg.Any<CancellationToken>());
        await provider.DidNotReceive().RefundAsync(
            Arg.Is<RefundReference>(r => r.Payee == ConnectionOwner.Studio(Venue)), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    private static GenerateLiqPayCheckoutHandler NewCheckoutHandler(SeededOrders orders, IPaymentProviderCredentialResolver resolver)
    {
        var entitlements = Substitute.For<IProEntitlementQuery>();
        entitlements.IsProAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(true);
        entitlements.IsProAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(true);
        return new(new SeededPayments(), new OrderProvisioner(orders), new PassThroughSignature(), resolver,
            entitlements, NullLogger<GenerateLiqPayCheckoutHandler>.Instance);
    }

    private static CreateMonobankInvoiceHandler NewMonobankHandler(SeededOrders orders, IPaymentProviderCredentialResolver resolver) =>
        new(new SeededPayments(), new OrderProvisioner(orders), new FakeMonobankApiClient(), resolver,
            new OnlineCheckoutConnectionRepository(), new OnlineCheckoutAlwaysProEntitlement());
}

// Records what the handler asked for rather than what it did with the answer: the defect this issue
// closes is entirely about WHICH party is resolved, and a resolver that returns one usable credential
// for everyone cannot tell a correct routing from a wrong one.
internal sealed class RecordingCredentialResolver : IPaymentProviderCredentialResolver
{
    public ConnectionOwner? LastOwner { get; private set; }

    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
    {
        LastOwner = owner;
        return Task.FromResult(new ResolvedProviderCredential("credential", IsPlatformFallback: false, PublicKey: "public-key"));
    }
}

internal sealed class PassThroughSignature : ILiqPaySignatureService
{
    public string EncodeData(object payload) => "data";
    public string ComputeSignature(string data, string privateKey) => "signature";
    public bool VerifySignature(string data, string signature, string privateKey) => true;
}

internal sealed class SeededOrders : IOrderRepository
{

    private readonly List<Order> _store = [];
    public void Seed(Order order) => _store.Add(order);
    public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
    public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.TenantId == tenantId && o.SubjectRefs.Contains(subjectRef)));
    public Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.TenantId == tenantId).ToList());
    public Task<IReadOnlyList<Order>> GetUnattemptedAsync(
        DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>([]);
    public Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.ClientId == clientId).ToList());
    public Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee && o.CreatedAt >= from && o.CreatedAt <= to).ToList());
    public Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Order>>(_store.Where(o => o.Payee == payee).ToList());
    public Task AddAsync(Order order, CancellationToken ct) { _store.Add(order); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

internal sealed class SeededPayments : IPaymentRepository
{
    public void DiscardUnsaved() => throw new NotSupportedException();

    // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6425 — Refund-kind sibling; unused by this fixture's tests.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    private readonly List<Payment> _store = [];
    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef));
    public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId && p.OrderId == orderId).ToList());
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
        => Task.FromResult<Payment?>(null);
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(0);
    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(0);
    public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.Provider == provider && p.Status == PaymentStatus.Pending
           && (credentialProven || p.MonobankInvoiceId is not null || p.PosOperationToken is not null
       || p.Kind == SettlementKind.Refund)));
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.ClientId == clientId).ToList());
    public Task AddAsync(Payment payment, CancellationToken ct) { _store.Add(payment); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    // #4612 — the fake commits for real, so it answers true. The FALSE path (the order-id index
    // refusing a concurrent duplicate) is a PostgreSQL fact and is proved against a real database,
    // not here; a fake that could return false on demand would only ever prove the handler reads
    // the bool it was handed.
    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct) => Task.FromResult(true);
}
