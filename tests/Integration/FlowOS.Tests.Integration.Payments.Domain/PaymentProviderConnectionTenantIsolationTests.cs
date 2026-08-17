using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentProviderConnectionTenantIsolationTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async Task InitializeAsync()
    {
        var databaseName = $"pay_conn_isolation_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    [Fact]
    public async Task GetByTenant_ReturnsOnlyOwnTenantConnections()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var userId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var c1 = PaymentProviderConnection.Connect(tenant1, PaymentProvider.Monobank, new ProviderCredential("cipher1"), null, userId, now);
            var c2 = PaymentProviderConnection.Connect(tenant2, PaymentProvider.LiqPay, new ProviderCredential("cipher2"), null, userId, now);
            await repo.AddAsync(c1, CancellationToken.None);
            await repo.AddAsync(c2, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var result = await repo.GetByTenantAsync(tenant1, CancellationToken.None);

            Assert.Single(result);
            Assert.Equal(tenant1, result[0].TenantId);
        }
    }

    [Fact]
    public async Task FindAsync_CrossTenantLookup_ReturnsNull()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var owner = TenantId.New();
        var other = TenantId.New();
        var userId = Guid.NewGuid();

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(owner, PaymentProvider.Monobank, new ProviderCredential("cipher"), null, userId, DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var result = await repo.FindAsync(other, PaymentProvider.Monobank, CancellationToken.None);

            Assert.Null(result);
        }
    }

    [Fact]
    public async Task PayoutDestination_RoundTripsThroughRealDatabase()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var userId = Guid.NewGuid();
        var payout = new PayoutDestination("IBAN •• 4821", "ФОП Іванов");

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(tenant, PaymentProvider.Monobank, new ProviderCredential("cipher"), payout, userId, DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var loaded = await repo.FindAsync(tenant, PaymentProvider.Monobank, CancellationToken.None);

            Assert.Equal("IBAN •• 4821", loaded!.PayoutDestination!.Value.MaskedAccountDisplay);
            Assert.Equal("ФОП Іванов", loaded.PayoutDestination!.Value.RecipientDisplayName);
        }
    }

    [Fact]
    public void TenantScopeGuard_WithDifferentTenant_ThrowsIsolationViolation()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(otherTenant));

        var connection = PaymentProviderConnection.Connect(
            ownerTenant, PaymentProvider.Monobank, new ProviderCredential("cipher"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, connection));
    }

    [Fact]
    public void TenantScopeGuard_WithMatchingTenant_AllowsAccess()
    {
        var tenantId = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var connection = PaymentProviderConnection.Connect(
            tenantId, PaymentProvider.LiqPay, new ProviderCredential("cipher"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);

        TenantScopeGuard.EnsureTenantAccess(accessor, connection);
    }
}
