using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #3443 — the repoint against a REAL database, because a fake repository cannot tell you whether the
// append was ever WRITTEN. A fake's SaveChanges is a no-op over an object the test already mutated in
// memory, so the reschedule's whole point — that the new booking reads as paid on a later request, from
// another context — is exactly what it cannot observe. Measured, not assumed: deleting the handler's
// `SaveChangesAsync` leaves all eight reschedule component tests green and turns only this one red.
//
// (The private `List<string>` behind `PrimitiveCollection` is snapshotted by EF's own default comparer;
// removing the explicit one in PaymentsDbContext.cs:148-154 does NOT break this. It is documentation of
// intent there, not the thing keeping this test green.)
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OrderRepointPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_order_repoint_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    // #8150 — the deadline is a column (the migration), and the status read hands it to the student's row: written, then read back from ANOTHER context through the same handler the
    // feed uses. A fake repository cannot tell a column from a field.
    [Fact]
    public async Task TheDeadlineOfAnOrder_IsPersisted_AndTheStatusReadReturnsIt()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string withDeadline = "booking-33333333-3333-3333-3333-333333333333";
        const string withoutDeadline = "booking-44444444-4444-4444-4444-444444444444";
        var payBy = new DateTimeOffset(2026, 10, 25, 14, 30, 0, TimeSpan.Zero);

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.Orders.Add(Order.Create(tenant, ConnectionOwner.Studio(tenant), client, withDeadline, 35000, "Хатха", DateTimeOffset.UtcNow, payByUtc: payBy));
            ctx.Orders.Add(Order.Create(tenant, ConnectionOwner.Studio(tenant), client, withoutDeadline, 35000, "Хатха", DateTimeOffset.UtcNow));
            await ctx.SaveChangesAsync();
        }

        await using var read = new PaymentsDbContext(Options());
        var handler = new GetPaymentStatusByOrderIdQueryHandler(new PaymentRepository(read), new OrderRepository(read));

        var stated = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, withDeadline), CancellationToken.None);
        var none = await handler.HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, withoutDeadline), CancellationToken.None);

        Assert.Equal(payBy, stated.PayByUtc);
        Assert.Equal(35000, stated.OutstandingKopecks);
        Assert.Null(none.PayByUtc);
    }

    [Fact]
    public async Task RepointingASettledOrder_Persists_AndTheNewBookingReadsAsPaid()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string oldRef = "booking-11111111-1111-1111-1111-111111111111";
        const string newRef = "booking-22222222-2222-2222-2222-222222222222";

        // A paid booking, written the way the checkout + callback path writes it.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, oldRef, 30000, "Хатха-йога", DateTimeOffset.UtcNow);
            ctx.Orders.Add(order);
            var payment = Payment.Create(tenant, order.Id, client, oldRef, 30000, "Хатха-йога");
            payment.MarkCompleted("{}", DateTimeOffset.UtcNow);
            ctx.Payments.Add(payment);
            await ctx.SaveChangesAsync();
        }

        // The reschedule, through the same handler RescheduleClient resolves. Same-priced target class:
        // this test is about the round trip persisting, not about the #3447 balance-restatement branch.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new RepointOrderSubjectHandler(new OrderRepository(ctx), new PaymentRepository(ctx), new DiscountCouponRepository(ctx))
                .HandleAsync(
                    new RepointOrderSubjectCommand(tenant, oldRef, newRef, 30000, "Хатха-йога"),
                    CancellationToken.None);
        }

        // A FRESH context: nothing below can be served by a tracked in-memory instance.
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var orders = new OrderRepository(ctx);

            var byNewRef = await orders.FindBySubjectRefAsync(tenant, newRef, CancellationToken.None);
            Assert.NotNull(byNewRef);
            Assert.Equal([oldRef, newRef], byNewRef!.SubjectRefs);
            Assert.Equal(newRef, byNewRef.CurrentSubjectRef);

            // The trail survives the round trip: #3444 reaches this money from the CANCELLED booking's key.
            var byOldRef = await orders.FindBySubjectRefAsync(tenant, oldRef, CancellationToken.None);
            Assert.Equal(byNewRef.Id, byOldRef!.Id);

            // Exactly one settlement row for one student payment — the assertion the carry-forward failed.
            var settlements = await new PaymentRepository(ctx).GetByOrderAsync(byNewRef.Id, tenant, CancellationToken.None);
            Assert.Single(settlements);
            Assert.Equal(oldRef, settlements[0].ProviderOrderRef);

            // And the effect: asked by the NEW booking, the money reads as settled with no attempt of its
            // own — which is what withholds the pay key.
            var view = await new GetPaymentStatusByOrderIdQueryHandler(new PaymentRepository(ctx), orders)
                .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, newRef), CancellationToken.None);
            Assert.Equal(PaymentStatus.Completed, view.Status);
            Assert.Equal(0, view.OutstandingKopecks);
            Assert.False(view.HasAttemptUnderThisRef);
        }
    }

    // #12311 — the confirmation drained first and the new booking got an order of its own. After the repoint the old order answers for the new booking and the second is voided.
    [Fact]
    public async Task ASecondOrderProvisionedBeforeTheRepoint_IsVoided_AndTheOldOrderAnswersForTheNewBooking()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        const string from = "booking-55555555-5555-5555-5555-555555555555";
        const string to = "booking-66666666-6666-6666-6666-666666666666";
        var createdAt = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        var old = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, from, 35000, "Хатха", createdAt);
        var second = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, to, 35000, "Хатха", createdAt.AddMinutes(1));

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.Orders.Add(old);
            ctx.Orders.Add(second);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            await new RepointOrderSubjectHandler(new OrderRepository(ctx), new PaymentRepository(ctx), new DiscountCouponRepository(ctx))
                .HandleAsync(new RepointOrderSubjectCommand(tenant, from, to, 35000, "Хатха"), CancellationToken.None);
        }

        await using var read = new PaymentsDbContext(Options());
        var standing = await new OrderRepository(read).FindBySubjectRefAsync(tenant, to, CancellationToken.None);

        Assert.Equal(old.Id, standing!.Id);
        Assert.False(standing.IsVoided);
        Assert.True((await read.Orders.SingleAsync(o => o.Id == second.Id)).IsVoided);
    }
}
