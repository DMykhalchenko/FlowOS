// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

/// <summary>
/// #7462 (DEC-268, D25-O3/O4) — the students' half of a space's «надійшло»: the money that moved and stayed, summed in SQL at the moment it settled. A Charge completed online or a Cash row accepted by the host
/// counts; a payment still pending, a comp, a refund, another studio's, and a teacher's own order do not; the window's end is exclusive.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class TenantReceivedInWindowTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset From = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 11, 1, 0, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"pay_received_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    private static DateTimeOffset At(int month, int day, int hour = 12) => new(2026, month, day, hour, 0, 0, TimeSpan.Zero);

    private static (Order Order, Payment Payment) Row(TenantId tenant, ConnectionOwner payee, long kopecks, SettlementKind kind = SettlementKind.Charge)
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, payee, client, "slot-" + Guid.NewGuid().ToString("N"), kopecks, "Хатха", At(10, 1));
        var payment = Payment.Create(tenant, order.Id, client, "ref-" + Guid.NewGuid().ToString("N"), kopecks, "Хатха", kind);
        return (order, payment);
    }

    [Fact]
    public async Task TheReceivedSum_IsTheMoneyThatSettledInTheWindowToThisStudio_AndNothingElse()
    {
        var tenant = TenantId.New();
        var studio = ConnectionOwner.Studio(tenant);

        var online = Row(tenant, studio, 40_000); online.Payment.MarkCompleted("{}", At(10, 12));
        var atTheDesk = Row(tenant, studio, 15_000, SettlementKind.Cash); atTheDesk.Payment.Accept("cash", At(10, 31, 23));
        var lastMonth = Row(tenant, studio, 99_000); lastMonth.Payment.MarkCompleted("{}", At(9, 30));
        var onTheEnd = Row(tenant, studio, 1_000); onTheEnd.Payment.MarkCompleted("{}", To);
        var pending = Row(tenant, studio, 25_000);
        var other = TenantId.New();
        var anotherStudio = Row(other, ConnectionOwner.Studio(other), 88_000); anotherStudio.Payment.MarkCompleted("{}", At(10, 12));
        var teachers = Row(tenant, ConnectionOwner.Practitioner(PlatformActorId.New()), 7_000); teachers.Payment.MarkCompleted("{}", At(10, 12));

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            foreach (var (order, payment) in new[] { online, atTheDesk, lastMonth, onTheEnd, pending, anotherStudio, teachers })
            {
                ctx.Orders.Add(order);
                ctx.Payments.Add(payment);
            }

            await ctx.SaveChangesAsync();
        }

        await using var read = new PaymentsDbContext(Options());
        var handler = new GetTenantReceivedInWindowQueryHandler(new PaymentRepository(read));

        Assert.Equal(55_000, await handler.HandleAsync(new GetTenantReceivedInWindowQuery(tenant, From, To), CancellationToken.None));
        Assert.Equal(99_000, await handler.HandleAsync(new GetTenantReceivedInWindowQuery(tenant, From.AddMonths(-1), From), CancellationToken.None));
        Assert.Equal(0, await handler.HandleAsync(new GetTenantReceivedInWindowQuery(TenantId.New(), From, To), CancellationToken.None));
    }
}
