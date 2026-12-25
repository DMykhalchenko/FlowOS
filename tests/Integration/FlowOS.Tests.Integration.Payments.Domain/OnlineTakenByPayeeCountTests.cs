// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// D52-X66 / DEC-433 (#12216) — what the monthly online-payment limit counts, translated by the real database: a payee's online charges (monobank,
// LiqPay) completed in [from, to). A charge refunded later still counts; a terminal charge, an unpaid attempt, another payee and the edges of the
// window do not.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class OnlineTakenByPayeeCountTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset From = new(2026, 11, 30, 22, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset To = new(2026, 12, 31, 22, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_online_taken_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task CountsThePayeesOnlineChargesTakenInTheWindow_AndNothingElse()
    {
        var tenant = TenantId.New();
        var studio = ConnectionOwner.Studio(tenant);
        var teacher = ConnectionOwner.Practitioner(PlatformActorId.New());
        var inside = From.AddDays(10);

        await using (var seed = new PaymentsDbContext(Options()))
        {
            Add(seed, tenant, studio, "liqpay", PaymentProvider.LiqPay, inside);
            Add(seed, tenant, studio, "mono", PaymentProvider.Monobank, inside);
            Add(seed, tenant, studio, "refunded", PaymentProvider.LiqPay, inside, refunded: true);
            Add(seed, tenant, studio, "at-from", PaymentProvider.Monobank, From);
            Add(seed, tenant, studio, "at-to", PaymentProvider.Monobank, To);
            Add(seed, tenant, studio, "before", PaymentProvider.LiqPay, From.AddMinutes(-1));
            Add(seed, tenant, studio, "terminal", PaymentProvider.MonobankTerminal, inside);
            Add(seed, tenant, studio, "pending", PaymentProvider.LiqPay, completedAt: null);
            Add(seed, tenant, teacher, "teacher", PaymentProvider.LiqPay, inside);
            await seed.SaveChangesAsync();
        }

        await using var ctx = new PaymentsDbContext(Options());
        var repository = new PaymentRepository(ctx);

        Assert.Equal(4, await repository.CountOnlineTakenByPayeeInWindowAsync(studio, From, To, CancellationToken.None));
        Assert.Equal(1, await repository.CountOnlineTakenByPayeeInWindowAsync(teacher, From, To, CancellationToken.None));
    }

    private static void Add(
        PaymentsDbContext db, TenantId tenant, ConnectionOwner payee, string reference, PaymentProvider provider, DateTimeOffset? completedAt, bool refunded = false)
    {
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = Order.Create(tenant, payee, client, $"booking-{reference}", 10000, reference, From);
        var payment = Payment.Create(tenant, order.Id, client, reference, 10000, reference, provider: provider);
        if (completedAt is { } at)
            payment.MarkCompleted("callback", at);
        if (refunded)
        {
            payment.MarkRefundOwed(RefundOwedReason.GiftNotActivated, To.AddDays(1));
            payment.MarkRefunded("returned", To.AddDays(1));
        }

        db.Orders.Add(order);
        db.Payments.Add(payment);
    }
}
