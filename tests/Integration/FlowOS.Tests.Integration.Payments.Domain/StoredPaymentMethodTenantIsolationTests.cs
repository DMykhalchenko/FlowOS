using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

[Trait("Category", "RequiresContainer")]
public sealed class StoredPaymentMethodTenantIsolationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_stored_payment_methods_isolation_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
            .Options;

    [Fact]
    public async Task GetByClient_ReturnsOnlyOwnTenantMethods()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant1 = TenantId.New();
        var tenant2 = TenantId.New();
        var client = new PaymentClientId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new StoredPaymentMethodRepository(ctx);
            var m1 = StoredPaymentMethod.Save(tenant1, client, PaymentProvider.Monobank, new ProviderToken("enc:t1"), "hash-t1", new MaskedCardDisplay("Visa", "1902", null, null), now);
            var m2 = StoredPaymentMethod.Save(tenant2, client, PaymentProvider.Monobank, new ProviderToken("enc:t2"), "hash-t2", new MaskedCardDisplay("Visa", "1234", null, null), now);
            await repo.TryAddAsync(m1, CancellationToken.None);
            await repo.TryAddAsync(m2, CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new StoredPaymentMethodRepository(ctx);
            var result = await repo.GetByClientAsync(tenant1, client, CancellationToken.None);

            Assert.Single(result);
            Assert.Equal(tenant1, result[0].TenantId);
        }
    }

    [Fact]
    public async Task FindActiveByTokenHash_RoundTripsThroughRealDatabase_AndRevokeExcludesFromActiveLookup()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var client = new PaymentClientId(Guid.NewGuid());
        const string tokenHash = "hash-real-db-token";
        StoredPaymentMethodId savedId;

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new StoredPaymentMethodRepository(ctx);
            var method = StoredPaymentMethod.Save(tenant, client, PaymentProvider.LiqPay, new ProviderToken("enc:real-db-token"), tokenHash, new MaskedCardDisplay("Mastercard", "4444", null, null), DateTimeOffset.UtcNow);
            savedId = method.Id;
            await repo.TryAddAsync(method, CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new StoredPaymentMethodRepository(ctx);
            var found = await repo.FindActiveByTokenHashAsync(tenant, client, PaymentProvider.LiqPay, tokenHash, CancellationToken.None);
            Assert.NotNull(found);
            Assert.Equal("Mastercard", found!.Display.Brand);
            // The stored value is whatever ciphertext the Application layer handed the aggregate —
            // never the raw provider token — this repository/EF layer treats it opaquely either way.
            Assert.Equal("enc:real-db-token", found.ProviderToken.Value);

            found.Revoke(DateTimeOffset.UtcNow);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new StoredPaymentMethodRepository(ctx);
            var afterRevoke = await repo.FindActiveByTokenHashAsync(tenant, client, PaymentProvider.LiqPay, tokenHash, CancellationToken.None);
            Assert.Null(afterRevoke); // the unique-active-token index scope excludes revoked rows

            var byId = await repo.FindAsync(savedId, tenant, CancellationToken.None);
            Assert.Equal(StoredPaymentMethodStatus.Revoked, byId!.Status);
        }
    }

    [Fact]
    public void TenantScopeGuard_WithDifferentTenant_ThrowsIsolationViolation()
    {
        var ownerTenant = TenantId.New();
        var otherTenant = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(otherTenant));

        var method = StoredPaymentMethod.Save(
            ownerTenant, new PaymentClientId(Guid.NewGuid()), PaymentProvider.Monobank,
            new ProviderToken("enc:t"), "hash-t", new MaskedCardDisplay("Visa", "1902", null, null), DateTimeOffset.UtcNow);

        Assert.Throws<TenantScopeViolationException>(() => TenantScopeGuard.EnsureTenantAccess(accessor, method));
    }

    [Fact]
    public void TenantScopeGuard_WithMatchingTenant_AllowsAccess()
    {
        var tenantId = TenantId.New();
        var accessor = new ScopedTenantContextAccessor();
        using var _ = accessor.BeginScope(TenantScope.ForTenant(tenantId));

        var method = StoredPaymentMethod.Save(
            tenantId, new PaymentClientId(Guid.NewGuid()), PaymentProvider.LiqPay,
            new ProviderToken("enc:t"), "hash-t", new MaskedCardDisplay("Visa", "1902", null, null), DateTimeOffset.UtcNow);

        TenantScopeGuard.EnsureTenantAccess(accessor, method);
    }
}
