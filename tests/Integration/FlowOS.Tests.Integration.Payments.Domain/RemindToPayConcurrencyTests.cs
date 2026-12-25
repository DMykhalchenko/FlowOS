using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #7329 (A7) - «at most one manual reminder per order per 24 hours» is a read followed by a write. Two hosts pressing «Нагадати» at the same
// moment (or one host tapping twice) would both read «not asked yet» and both announce it. The per-order lock makes them take turns, so exactly one
// asks and the rest are told it was asked a moment ago. Each attempt has its own context, as in production, and the attempts are released together
// and repeated with fresh orders: a race that happens to lose once proves nothing.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class RemindToPayConcurrencyTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_remind_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task ManyRequestsAtOnce_LeaveExactlyOneReminder_PerOrder()
    {
        const int Attempts = 8;
        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());

        for (var round = 0; round < 3; round++)
        {
            var subject = $"booking-{Guid.NewGuid()}";
            await using (var seed = new PaymentsDbContext(Options()))
            {
                seed.Orders.Add(Order.Create(tenant, ConnectionOwner.Studio(tenant), client, subject, 30000, "class", DateTimeOffset.UtcNow.AddHours(-2)));
                await seed.SaveChangesAsync();
            }

            using var gate = new ManualResetEventSlim(false);
            var tasks = Enumerable.Range(0, Attempts).Select(_ => Task.Run(async () =>
            {
                gate.Wait();
                await using var ctx = new PaymentsDbContext(Options());
                var handler = new RemindToPayHandler(new OrderRepository(ctx), new PaymentRepository(ctx), TimeProvider.System);
                try
                {
                    await handler.HandleAsync(new RemindToPayCommand(tenant, ConnectionOwner.Studio(tenant), subject, PlatformActorId.New()), default);
                    return true;
                }
                catch (InvalidOperationException ex) when (ex.Message == "payment.reminder_too_soon")
                {
                    return false;
                }
            })).ToList();

            gate.Set();
            var results = await Task.WhenAll(tasks);

            Assert.Equal(1, results.Count(asked => asked));
        }
    }
}
