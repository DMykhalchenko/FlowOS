using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #8697 — the erasure has to survive a round trip through the real database: the placeholder client id, the
// cleared columns and the untouched ledger are what a later reader finds, not what the aggregate held in memory.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class ErasePaymentRecordsPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_erase_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    private async Task<(OrderId Order, PaymentId Payment)> SeedAsync(TenantId tenant, PaymentClientId client)
    {
        var now = new DateTimeOffset(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, $"booking-{Guid.NewGuid():N}", 30000, "Хатха-йога", now.AddDays(-1));
        order.BackfillClientDisplayName("Марія Іваненко");
        var payment = Payment.Create(tenant, order.Id, client, $"ref-{Guid.NewGuid():N}", 30000, "Хатха-йога", clientDisplayName: "Марія Іваненко");
        payment.MarkCompleted("{\"payer\":\"Марія\"}", now.AddHours(-2));
        payment.MarkRefunded("Марія хворіє", now.AddHours(-1));

        await using var ctx = new PaymentsDbContext(Options());
        ctx.Orders.Add(order);
        ctx.Payments.Add(payment);
        await ctx.SaveChangesAsync();
        return (order.Id, payment.Id);
    }

    private async Task<ErasePaymentRecordsResult> EraseAsync(TenantId tenant, PaymentClientId client)
    {
        await using var ctx = new PaymentsDbContext(Options());
        var handler = new ErasePaymentRecordsForClientHandler(new OrderRepository(ctx), new PaymentRepository(ctx), new DiscountCouponRepository(ctx), TimeProvider.System);
        return await handler.HandleAsync(new ErasePaymentRecordsForClientCommand(tenant, client), default);
    }

    [Fact]
    public async Task ErasedRowsReadBackAnonymised_WithTheLedgerIntact()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var (orderId, paymentId) = await SeedAsync(tenant, client);

        var result = await EraseAsync(tenant, client);

        Assert.Equal(new ErasePaymentRecordsResult(1, 1), result);
        await using var read = new PaymentsDbContext(Options());
        var order = await read.Orders.SingleAsync(o => o.Id == orderId);
        var payment = await read.Payments.SingleAsync(p => p.Id == paymentId);
        Assert.NotEqual(client, order.ClientId);
        Assert.Null(order.ClientDisplayName);
        Assert.Equal(string.Empty, order.Description);
        Assert.NotEqual(client, payment.ClientId);
        Assert.Null(payment.ClientDisplayName);
        Assert.Equal(string.Empty, payment.Description);
        Assert.Null(payment.CallbackData);
        Assert.Null(payment.RefundReason);
        Assert.Equal(30000, order.AmountDueKopecks);
        Assert.Equal(30000, payment.AmountKopecks);
        Assert.Equal(PaymentStatus.Refunded, payment.Status);
        Assert.NotNull(payment.CompletedAt);
        Assert.NotNull(payment.RefundedAt);
        Assert.Equal(0, await read.Payments.CountAsync(p => p.ClientId == client));
        Assert.Equal(0, await read.Orders.CountAsync(o => o.ClientId == client));
    }

    [Fact]
    public async Task ARepeat_ChangesNothing()
    {
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        await SeedAsync(tenant, client);
        await EraseAsync(tenant, client);

        var second = await EraseAsync(tenant, client);

        Assert.Equal(new ErasePaymentRecordsResult(0, 0), second);
    }

    [Fact]
    public async Task TwoErasedClientsOfOneTenant_CollideWithNothing()
    {
        var tenant = TenantId.New();
        var one = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var two = PaymentClientId.ForCrmClient(Guid.NewGuid());
        await SeedAsync(tenant, one);
        await SeedAsync(tenant, two);

        await EraseAsync(tenant, one);
        await EraseAsync(tenant, two);

        await using var read = new PaymentsDbContext(Options());
        var clients = await read.Orders.Where(o => o.TenantId == tenant).Select(o => o.ClientId).ToListAsync();
        Assert.Equal(2, clients.Distinct().Count());
        Assert.DoesNotContain(one, clients);
        Assert.DoesNotContain(two, clients);
    }

    [Fact]
    public async Task AStudiosErasure_LeavesTheSameActorsRowsInAnotherStudio()
    {
        var studio = TenantId.New();
        var otherStudio = TenantId.New();
        var actor = PaymentClientId.ForPlatformActor(PlatformActorId.New());
        await SeedAsync(studio, actor);
        var (otherOrder, _) = await SeedAsync(otherStudio, actor);

        await EraseAsync(studio, actor);

        await using var read = new PaymentsDbContext(Options());
        var untouched = await read.Orders.SingleAsync(o => o.Id == otherOrder);
        Assert.Equal(actor, untouched.ClientId);
        Assert.Equal("Марія Іваненко", untouched.ClientDisplayName);
    }
}
