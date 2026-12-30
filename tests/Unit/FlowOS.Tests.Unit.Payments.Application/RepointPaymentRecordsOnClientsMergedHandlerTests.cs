using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class MethodRepository(IEnumerable<StoredPaymentMethod> seed) : IStoredPaymentMethodRepository
{
    private readonly List<StoredPaymentMethod> _store = [.. seed];

    public Task<StoredPaymentMethod?> FindAsync(StoredPaymentMethodId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));

    public Task<StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(m => m.TenantId == tenantId && m.ClientId == clientId && m.Provider == provider
            && m.TokenHash == tokenHash && m.Status == StoredPaymentMethodStatus.Active));

    public Task<IReadOnlyList<StoredPaymentMethod>> GetByClientAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<StoredPaymentMethod>>(_store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).ToList());

    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult(_store.Any(m => m.TenantId == tenantId && m.ClientId == clientId && m.Status == StoredPaymentMethodStatus.Active));

    public Task<bool> TryAddAsync(StoredPaymentMethod method, CancellationToken ct)
    {
        _store.Add(method);
        return Task.FromResult(true);
    }

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two CRM clients: every order, settlement row and card on file billed under
// the retired client moves onto the survivor; only the payer reference changes.
public sealed class RepointPaymentRecordsOnClientsMergedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid SurvivorId = Guid.NewGuid();
    private static readonly Guid RetiredId = Guid.NewGuid();
    private static readonly PaymentClientId Survivor = PaymentClientId.ForCrmClient(SurvivorId);
    private static readonly PaymentClientId Retired = PaymentClientId.ForCrmClient(RetiredId);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static StoredPaymentMethod Card(TenantId tenant, PaymentClientId client, string hash) =>
        StoredPaymentMethod.Save(tenant, client, PaymentProvider.Monobank, new ProviderToken($"cipher-{hash}"), hash, new MaskedCardDisplay("Visa", "1902", null, null), Now);

    private static RepointPaymentRecordsOnClientsMergedHandler Handler(SeedableOrderRepository orders, SeedablePaymentRepository payments, IStoredPaymentMethodRepository methods) =>
        new(orders, payments, methods, new InMemoryDiscountCoupons(), new FixedClock());

    private static RepointPaymentRecordsOnClientsMergedCommand Merge(TenantId tenant) => new(tenant, SurvivorId, RetiredId, Survivor);

    private static readonly PaymentClientId SurvivorAccount = PaymentClientId.ForPlatformActor(new PlatformActorId(Guid.NewGuid()));

    // #12079 — the survivor is linked to an account, so its own rows and every reader use the account id (IPaymentPayerResolver).
    private static RepointPaymentRecordsOnClientsMergedCommand MergeIntoLinked(TenantId tenant) => new(tenant, SurvivorId, RetiredId, SurvivorAccount);

    [Fact]
    public async Task OrdersPaymentsAndCards_OfTheRetiredClient_MoveOntoTheSurvivor_WithTheirMoneyUntouched()
    {
        var tenant = TenantId.New();
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), Retired, "booking-a", 25_000, "class", Now);
        orders.Seed(order);
        var payment = Payment.Create(tenant, order.Id, Retired, "booking-a", 25_000, "class");
        payment.MarkCompleted("{}", Now);
        payments.Seed(payment);
        var card = Card(tenant, Retired, "h1");
        card.ClearDomainEvents();

        var result = await Handler(orders, payments, new MethodRepository([card])).HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(new RepointPaymentRecordsOnClientsMergedResult(1, 1, 1), result);
        Assert.Equal(Survivor, order.ClientId);
        Assert.Equal(25_000, order.AmountDueKopecks);
        Assert.Equal(Survivor, payment.ClientId);
        Assert.Equal(25_000, payment.AmountKopecks);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(Survivor, card.ClientId);
        Assert.Equal(StoredPaymentMethodStatus.Active, card.Status);
        Assert.Single(card.DomainEvents.OfType<StoredPaymentMethodClientRepointedOnMerge>());
    }

    [Fact]
    public async Task ARowOfAnotherTenant_UnderTheSameClientId_IsNotRewritten()
    {
        var tenant = TenantId.New();
        var other = TenantId.New();
        var orders = new SeedableOrderRepository();
        var foreign = Order.Create(other, ConnectionOwner.Studio(other), Retired, "booking-x", 10_000, "class", Now);
        orders.Seed(foreign);
        var foreignCard = Card(other, Retired, "hx");

        var result = await Handler(orders, new SeedablePaymentRepository(), new MethodRepository([foreignCard])).HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(new RepointPaymentRecordsOnClientsMergedResult(0, 0, 0), result);
        Assert.Equal(Retired, foreign.ClientId);
        Assert.Equal(Retired, foreignCard.ClientId);
    }

    [Fact]
    public async Task AnotherClientsRows_AreNotReached()
    {
        var tenant = TenantId.New();
        var bystander = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var orders = new SeedableOrderRepository();
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), bystander, "booking-b", 10_000, "class", Now);
        orders.Seed(order);

        await Handler(orders, new SeedablePaymentRepository(), new MethodRepository([])).HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(bystander, order.ClientId);
    }

    // The filtered unique index refuses a second ACTIVE row for one card; two copies of one card help nobody, so the retired copy is revoked
    // before it moves and the survivor's own stays the active one.
    [Fact]
    public async Task ACardTheSurvivorAlreadyHolds_IsRevokedOnTheRetiredCopy_AndTheSurvivorsStaysActive()
    {
        var tenant = TenantId.New();
        var held = Card(tenant, Survivor, "same-card");
        var duplicate = Card(tenant, Retired, "same-card");

        await Handler(new SeedableOrderRepository(), new SeedablePaymentRepository(), new MethodRepository([held, duplicate])).HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(StoredPaymentMethodStatus.Active, held.Status);
        Assert.Equal(StoredPaymentMethodStatus.Revoked, duplicate.Status);
        Assert.Equal(Survivor, duplicate.ClientId);
    }

    [Fact]
    public async Task ACardTheSurvivorDoesNotHold_MovesAsActive()
    {
        var tenant = TenantId.New();
        var held = Card(tenant, Survivor, "card-one");
        var other = Card(tenant, Retired, "card-two");

        await Handler(new SeedableOrderRepository(), new SeedablePaymentRepository(), new MethodRepository([held, other])).HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(StoredPaymentMethodStatus.Active, other.Status);
        Assert.Equal(Survivor, other.ClientId);
    }

    [Fact]
    public async Task CalledTwice_TheSecondRunFindsNothingLeft()
    {
        var tenant = TenantId.New();
        var orders = new SeedableOrderRepository();
        orders.Seed(Order.Create(tenant, ConnectionOwner.Studio(tenant), Retired, "booking-a", 10_000, "class", Now));
        var handler = Handler(orders, new SeedablePaymentRepository(), new MethodRepository([Card(tenant, Retired, "h1")]));

        var first = await handler.HandleAsync(Merge(tenant), CancellationToken.None);
        var second = await handler.HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal(new RepointPaymentRecordsOnClientsMergedResult(1, 0, 1), first);
        Assert.Equal(new RepointPaymentRecordsOnClientsMergedResult(0, 0, 0), second);
    }

    [Fact]
    public async Task IntoASurvivorLinkedToAnAccount_TheRowsLandUnderTheAccount_NotUnderItsClientId()
    {
        var tenant = TenantId.New();
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), Retired, "booking-a", 25_000, "class", Now);
        orders.Seed(order);
        var payment = Payment.Create(tenant, order.Id, Retired, "booking-a", 25_000, "class");
        payments.Seed(payment);
        var card = Card(tenant, Retired, "h1");

        var result = await Handler(orders, payments, new MethodRepository([card])).HandleAsync(MergeIntoLinked(tenant), CancellationToken.None);

        Assert.Equal(new RepointPaymentRecordsOnClientsMergedResult(1, 1, 1), result);
        Assert.Equal(SurvivorAccount, order.ClientId);
        Assert.Equal(SurvivorAccount, payment.ClientId);
        Assert.Equal(SurvivorAccount, card.ClientId);
        Assert.Equal(StoredPaymentMethodStatus.Active, card.Status);
    }

    [Fact]
    public async Task IntoASurvivorLinkedToAnAccount_ACardItHoldsUnderTheAccount_RevokesTheRetiredCopy()
    {
        var tenant = TenantId.New();
        var held = Card(tenant, SurvivorAccount, "same-card");
        var duplicate = Card(tenant, Retired, "same-card");

        await Handler(new SeedableOrderRepository(), new SeedablePaymentRepository(), new MethodRepository([held, duplicate]))
            .HandleAsync(MergeIntoLinked(tenant), CancellationToken.None);

        Assert.Equal(StoredPaymentMethodStatus.Active, held.Status);
        Assert.Equal(StoredPaymentMethodStatus.Revoked, duplicate.Status);
        Assert.Equal(SurvivorAccount, duplicate.ClientId);
    }

    // A card the linked survivor saved before the link still sits under its client id; it is the same card all the same.
    [Fact]
    public async Task IntoASurvivorLinkedToAnAccount_ACardItHoldsUnderItsClientId_AlsoRevokesTheRetiredCopy()
    {
        var tenant = TenantId.New();
        var held = Card(tenant, Survivor, "same-card");
        var duplicate = Card(tenant, Retired, "same-card");

        await Handler(new SeedableOrderRepository(), new SeedablePaymentRepository(), new MethodRepository([held, duplicate]))
            .HandleAsync(MergeIntoLinked(tenant), CancellationToken.None);

        Assert.Equal(StoredPaymentMethodStatus.Active, held.Status);
        Assert.Equal(StoredPaymentMethodStatus.Revoked, duplicate.Status);
    }

    // #8074 — the holder of a coupon is the client, so it follows the client id, and only within the tenant.
    [Fact]
    public async Task ACouponOfTheRetiredClient_MovesToTheSurvivor()
    {
        var tenant = TenantId.New();
        var coupons = new InMemoryDiscountCoupons();
        var moved = DiscountCoupon.Issue(tenant, RetiredId, 10, Guid.NewGuid(), Now);
        var foreign = DiscountCoupon.Issue(TenantId.New(), RetiredId, 10, Guid.NewGuid(), Now);
        coupons.Store.AddRange([moved, foreign]);

        await new RepointPaymentRecordsOnClientsMergedHandler(
                new SeedableOrderRepository(), new SeedablePaymentRepository(), new MethodRepository([]), coupons, new FixedClock())
            .HandleAsync(Merge(tenant), CancellationToken.None);

        Assert.Equal((SurvivorId, RetiredId), (moved.ClientId, foreign.ClientId));
    }
}
