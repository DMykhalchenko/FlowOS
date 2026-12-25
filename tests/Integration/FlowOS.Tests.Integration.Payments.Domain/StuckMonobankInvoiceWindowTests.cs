// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// #5073 — the reconciliation sweep's batch is a PREDICATE, and until now the only thing that exercised it
// was a hand-written fake in the unit suite whose Where clause is maintained alongside the real one by
// hand. That is the substitution BlockingPendingCountPersistenceTests exists to refuse for the same
// repository: a fake answers the predicate someone typed into the fake, not the SQL Postgres runs.
//
// The row's CreatedAt is stamped by Payment.Create from UtcNow and nothing may overwrite it, so the
// WINDOW is moved rather than the row — which is also exactly how the handler uses this query.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class StuckMonobankInvoiceWindowTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_stuck_mono_window_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task TheSweepQuery_ReturnsARowOnlyWhileItIsInsideBothEdgesOfTheWindow()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var payee = ConnectionOwner.Studio(tenant);
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var createdAt = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var order = Order.Create(tenant, payee, client, "booking-mono-window", 30000, "Хатха-йога", createdAt);
            ctx.Orders.Add(order);
            var payment = Payment.Create(
                tenant, order.Id, client, "booking-mono-window", 30000, "Хатха-йога", provider: PaymentProvider.Monobank);
            payment.AttachMonobankInvoice(
                new MonobankInvoiceId("inv-window"), "https://pay.monobank.ua/inv-window", createdAt);
            ctx.Payments.Add(payment);
            await ctx.SaveChangesAsync();
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repository = new PaymentRepository(ctx);

            // Inside both edges — the ordinary case, and the control without which the two refusals below
            // would pass for a query that simply returns nothing.
            var inside = await repository.GetStuckMonobankInvoicesAsync(
                createdBefore: createdAt.AddHours(2),
                createdNotBefore: createdAt.AddHours(-2),
                take: 50,
                CancellationToken.None);
            Assert.Single(inside);

            // Past the OLDER edge — the bound this issue adds. Before it, this row stayed at the head of
            // the batch until another worker's TTL happened to reap it.
            var agedOut = await repository.GetStuckMonobankInvoicesAsync(
                createdBefore: createdAt.AddHours(30),
                createdNotBefore: createdAt.AddHours(6),
                take: 50,
                CancellationToken.None);
            Assert.Empty(agedOut);

            // Still inside the provider's validity window — the pre-existing edge, asserted here so a
            // change to one edge cannot silently swallow the other.
            var tooYoung = await repository.GetStuckMonobankInvoicesAsync(
                createdBefore: createdAt.AddHours(-2),
                createdNotBefore: createdAt.AddHours(-30),
                take: 50,
                CancellationToken.None);
            Assert.Empty(tooYoung);
        }
    }
}
