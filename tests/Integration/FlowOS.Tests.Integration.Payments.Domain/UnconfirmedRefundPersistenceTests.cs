// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #10937 layer 7 — the two queries a refund flagged unconfirmed changes, against a REAL database: the sweep's filter (`RefundUnconfirmedAt == null` over a nullable DateTimeOffset) and the lookup of the
// attempt a host's row is about (a value-converted nullable PaymentId compared in a predicate). A fake repository answers a predicate the production query never runs.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class UnconfirmedRefundPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Anchor = new(2026, 11, 22, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_unconfirmed_refund_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task AFlaggedAttempt_LeavesTheSweepsQuery_AndIsFoundByTheLookupOfItsCharge()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());

        Payment flaggedCharge, flagged, openCharge, open;
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            flaggedCharge = await ACompletedLiqPayChargeAsync(ctx, tenant, client, "unconf-a");
            flagged = Payment.CreateRefundAttempt(tenant, flaggedCharge.OrderId, flaggedCharge, 10000, "unconf-a:refund:1", "host_settled", Anchor);
            flagged.MarkRefundUnconfirmed(Anchor.AddHours(25));

            openCharge = await ACompletedLiqPayChargeAsync(ctx, tenant, client, "unconf-b");
            open = Payment.CreateRefundAttempt(tenant, openCharge.OrderId, openCharge, 10000, "unconf-b:refund:1", "host_settled", Anchor);

            ctx.Payments.AddRange(flagged, open);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PaymentsDbContext(Options());
        var repository = new PaymentRepository(read);

        var stuck = await repository.GetStuckRefundsAsync(Anchor.AddDays(2), 50, CancellationToken.None);
        Assert.Contains(stuck, p => p.Id == open.Id);
        Assert.DoesNotContain(stuck, p => p.Id == flagged.Id);

        var found = await repository.FindUnconfirmedRefundOfAsync(tenant, flaggedCharge.Id, CancellationToken.None);
        Assert.Equal(flagged.Id, found!.Id);
        Assert.Equal(Anchor.AddHours(25), found.RefundUnconfirmedAt);

        Assert.Null(await repository.FindUnconfirmedRefundOfAsync(tenant, openCharge.Id, CancellationToken.None));
        Assert.Null(await repository.FindUnconfirmedRefundOfAsync(TenantId.New(), flaggedCharge.Id, CancellationToken.None));
    }

    private static async Task<Payment> ACompletedLiqPayChargeAsync(PaymentsDbContext ctx, TenantId tenant, PaymentClientId client, string reference)
    {
        var order = Order.Create(tenant, ConnectionOwner.Studio(tenant), client, reference, 10000, "Хатха-йога", Anchor);
        ctx.Orders.Add(order);
        var charge = Payment.Create(tenant, order.Id, client, reference, 10000, "Хатха-йога", provider: PaymentProvider.LiqPay);
        charge.MarkCompleted("callback", Anchor);
        charge.MarkRefundOwed(RefundOwedReason.BookingCancelled, Anchor);
        ctx.Payments.Add(charge);
        await ctx.SaveChangesAsync();
        return charge;
    }
}
