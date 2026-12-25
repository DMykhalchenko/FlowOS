// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

/// <summary>
/// Pentest A (#9891, OWASP A01) — what <c>GET /payments</c> lists (<c>GetByTenantAsync</c> / <c>CountByTenantAsync</c>) and what a payment
/// lookup finds is the asking tenant's own, on a real relational provider. The positive control — the owner sees its payment — is in
/// the same run.
/// </summary>
[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentTenantIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_tenant_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new PaymentsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(_connectionString).Options;

    [Fact]
    public async Task TheListAndTheCount_OfATenant_HoldOnlyItsOwnPayments_AndALookupFromAnotherTenantFindsNothing()
    {
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();
        var client = PaymentClientId.ForCrmClient(Guid.NewGuid());
        var paymentOfA = Payment.Create(tenantA, OrderId.New(), client, "ref-a-" + Guid.NewGuid().ToString("N"), 15000, "Class of studio A");
        var paymentOfB = Payment.Create(tenantB, OrderId.New(), client, "ref-b-" + Guid.NewGuid().ToString("N"), 9000, "Class of studio B");

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            ctx.Payments.AddRange(paymentOfA, paymentOfB);
            await ctx.SaveChangesAsync();
        }

        await using var read = new PaymentsDbContext(Options());
        var repository = new PaymentRepository(read);

        var listedForA = await repository.GetByTenantAsync(tenantA, null, 0, 50, CancellationToken.None);
        var listedForB = await repository.GetByTenantAsync(tenantB, null, 0, 50, CancellationToken.None);

        Assert.Equal([paymentOfA.Id], listedForA.Select(p => p.Id).ToList());
        Assert.Equal([paymentOfB.Id], listedForB.Select(p => p.Id).ToList());
        Assert.Equal(1, await repository.CountByTenantAsync(tenantA, null, CancellationToken.None));
        Assert.NotNull(await repository.FindAsync(paymentOfA.Id, tenantA, CancellationToken.None));
        Assert.Null(await repository.FindAsync(paymentOfA.Id, tenantB, CancellationToken.None));
    }
}
