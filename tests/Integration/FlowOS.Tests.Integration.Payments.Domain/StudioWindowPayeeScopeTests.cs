// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

// INV-PAY-040 (#9066) — a hoteling practitioner's order carries the venue's TenantId, but it is the practitioner's money
// and the venue cannot act on it, so the venue's payment and debt windows must not list it.
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class StudioWindowPayeeScopeTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset T0 = new(2026, 10, 29, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_window_payee_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task StudioWindows_ListOnlyTheOrdersTheStudioIsThePayeeOf()
    {
        var venue = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var own = Order.Create(venue, ConnectionOwner.Studio(venue), client, "booking-9066-own", 10000, "Власний клас", T0);
        var guest = Order.Create(venue, ConnectionOwner.Practitioner(PlatformActorId.New()), client, "booking-9066-guest", 10000, "Клас гостя", T0);

        await using (var seed = new PaymentsDbContext(Options()))
        {
            seed.Orders.AddRange(own, guest);
            seed.Payments.Add(Payment.Create(venue, own.Id, client, "order-9066-own", 10000, "Власний клас", provider: PaymentProvider.LiqPay));
            seed.Payments.Add(Payment.Create(venue, guest.Id, client, "order-9066-guest", 10000, "Клас гостя", provider: PaymentProvider.LiqPay));
            await seed.SaveChangesAsync();
        }

        await using var ctx = new PaymentsDbContext(Options());
        // Payment.CreatedAt is stamped by the aggregate from the clock, so the window is deliberately wide.
        var from = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var payments = await new PaymentRepository(ctx).GetByTenantInWindowAsync(venue, from, to, CancellationToken.None);
        var orders = await new OrderRepository(ctx).GetByTenantInWindowAsync(venue, T0.AddDays(-1), T0.AddDays(1), CancellationToken.None);

        Assert.Equal(["order-9066-own"], payments.Select(p => p.ProviderOrderRef));
        Assert.Equal([own.Id], orders.Select(o => o.Id));
    }
}
