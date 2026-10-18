using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #6093, DEC-137 §4/§6 — this module's step of the orchestrated account merge: every order and
// settlement row billed under the retired actor's PaymentClientId moves onto the survivor's,
// idempotently, across every tenant the actor has ever paid in.
public sealed class RepointPaymentRecordsOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static readonly PaymentClientId RetiredClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(RetiredAccountId));
    private static readonly PaymentClientId SurvivorClient = PaymentClientId.ForPlatformActor(PlatformActorId.From(SurvivorAccountId));

    private static Order SeedOrder(SeedableOrderRepository orders, TenantId tenant, PaymentClientId clientId, string subjectRef, long amount = 10_000)
    {
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), clientId, subjectRef, amount, "class", DateTimeOffset.UtcNow);
        orders.Seed(order);
        return order;
    }

    [Fact]
    public async Task Handle_NeitherAccountHasAnyRecord_IsANoOp()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, payments);

        await handler.HandleAsync(new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        // No exception, no rows created — the ordinary case for a merge between two people who never
        // paid a studio directly (e.g. both always paid as a linked CRM client).
    }

    [Fact]
    public async Task Handle_AnOrderUnderTheRetiredActor_IsRepointedToTheSurvivor()
    {
        var orders = new SeedableOrderRepository();
        var tenant = TenantId.New();
        var order = SeedOrder(orders, tenant, RetiredClient, "booking-a", amount: 25_000);
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, new SeedablePaymentRepository());

        await handler.HandleAsync(new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(SurvivorClient, order.ClientId);
        // Untouched — only the payer reference moves.
        Assert.Equal(25_000, order.AmountDueKopecks);
        Assert.Equal(["booking-a"], order.SubjectRefs);
    }

    [Fact]
    public async Task Handle_APaymentUnderTheRetiredActor_IsRepointedToTheSurvivor()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var tenant = TenantId.New();
        var order = SeedOrder(orders, tenant, RetiredClient, "booking-a", amount: 25_000);
        var payment = Payment.Create(tenant, order.Id, RetiredClient, "booking-a", 25_000, "class");
        var createdAt = payment.CreatedAt;
        payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
        payments.Seed(payment);
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, payments);

        await handler.HandleAsync(new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(SurvivorClient, payment.ClientId);
        // Amount and timestamp intact — this command touches no money state.
        Assert.Equal(25_000, payment.AmountKopecks);
        Assert.Equal(createdAt, payment.CreatedAt);
        Assert.Equal(PaymentStatus.Completed, payment.Status);
    }

    [Fact]
    public async Task Handle_RecordsAcrossMultipleTenants_AreAllRepointed()
    {
        // PlatformActorId is tenant-less (DEC-011 (only its InstructorAssignment part is DEC-031's)) — a person can have paid at several studios.
        var orders = new SeedableOrderRepository();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var orderA = SeedOrder(orders, tenantA, RetiredClient, "booking-a");
        var orderB = SeedOrder(orders, tenantB, RetiredClient, "booking-b");
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, new SeedablePaymentRepository());

        await handler.HandleAsync(new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(SurvivorClient, orderA.ClientId);
        Assert.Equal(SurvivorClient, orderB.ClientId);
    }

    [Fact]
    public async Task Handle_AnotherActorsOrder_IsNotReached()
    {
        var orders = new SeedableOrderRepository();
        var tenant = TenantId.New();
        var untouchedClient = PaymentClientId.ForPlatformActor(PlatformActorId.New());
        var order = SeedOrder(orders, tenant, untouchedClient, "booking-a");
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, new SeedablePaymentRepository());

        await handler.HandleAsync(new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

        Assert.Equal(untouchedClient, order.ClientId);
    }

    // DEC-137 §6: a merge step must be safe to run twice. Once repointed, a redelivery finds nothing
    // left under the retired actor's ClientId and no-ops — the same idempotency shape as the sibling
    // merge steps (#6090/#6113).
    [Fact]
    public async Task Handle_CalledTwice_IsIdempotent()
    {
        var orders = new SeedableOrderRepository();
        var payments = new SeedablePaymentRepository();
        var tenant = TenantId.New();
        var order = SeedOrder(orders, tenant, RetiredClient, "booking-a");
        var payment = Payment.Create(tenant, order.Id, RetiredClient, "booking-a", 10_000, "class");
        payments.Seed(payment);
        var handler = new RepointPaymentRecordsOnMergeHandler(orders, payments);
        var command = new RepointPaymentRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId);

        await handler.HandleAsync(command, CancellationToken.None);
        await handler.HandleAsync(command, CancellationToken.None);

        Assert.Equal(SurvivorClient, order.ClientId);
        Assert.Equal(SurvivorClient, payment.ClientId);
    }
}
