// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #6409 — the T2P sweep's batch predicate against the SQL Postgres runs, not the unit fake's hand-copied Where
// (StuckMonobankInvoiceWindowTests' reasoning). The window is moved rather than the row, as the handler does.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class StuckTerminalChargeWindowTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_stuck_t2p_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task TheSweepQuery_ReturnsOnlyAHandedOffT2PChargeInsideBothEdgesOfTheWindow()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var createdAt = DateTimeOffset.UtcNow;
        PaymentId handedOff;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            // The row the sweep is for: a T2P attempt handed to the terminal app.
            var order = Order.Create(tenant, payee, client, "desk-t2p-window", 30000, "Хатха-йога", createdAt);
            ctx.Orders.Add(order);
            var t2p = Payment.Create(tenant, order.Id, client, "desk-t2p-window", 30000, "Хатха-йога", provider: PaymentProvider.MonobankTerminal);
            t2p.InitiatePosCharge(new PosOperationToken(t2p.Id.Value.ToString("D")), createdAt);
            ctx.Payments.Add(t2p);
            handedOff = t2p.Id;

            // Pending, same window, but not this rail's: a PrivatBank terminal charge is settled by check.php.
            var otherOrder = Order.Create(tenant, payee, client, "desk-privat-window", 30000, "Хатха-йога", createdAt);
            ctx.Orders.Add(otherOrder);
            var privat = Payment.Create(tenant, otherOrder.Id, client, "desk-privat-window", 30000, "Хатха-йога", provider: PaymentProvider.PrivatBankTerminal);
            privat.InitiatePosCharge(new PosOperationToken("privat-op-1"), createdAt);
            ctx.Payments.Add(privat);

            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repository = new PaymentRepository(ctx);

            var inside = await repository.GetStuckTerminalChargesAsync(
                createdBefore: createdAt.AddMinutes(5), createdNotBefore: createdAt.AddHours(-2), take: 20, CancellationToken.None);
            Assert.Equal(handedOff, Assert.Single(inside).Id);

            var agedOut = await repository.GetStuckTerminalChargesAsync(
                createdBefore: createdAt.AddHours(30), createdNotBefore: createdAt.AddHours(6), take: 20, CancellationToken.None);
            Assert.Empty(agedOut);

            var tooYoung = await repository.GetStuckTerminalChargesAsync(
                createdBefore: createdAt.AddMinutes(-2), createdNotBefore: createdAt.AddHours(-2), take: 20, CancellationToken.None);
            Assert.Empty(tooYoung);
        }
    }
}
