using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

file sealed class FakeEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext.Replace("enc:", string.Empty);
}

file sealed class FakeHostEnvironment : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "FlowOS.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    // Unused by IsDevelopment()/the resolver — never read in these tests.
    public IFileProvider ContentRootFileProvider { get; set; } = null!;
}

[Trait("Category", "RequiresContainer")]
[Collection(PaymentsPostgresCollection.Name)]
public sealed class PaymentProviderCredentialResolverTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"pay_resolver_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

    private static IConfiguration ConfigWith(string monoToken) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Monobank:Token"] = monoToken,
        }).Build();

    [Fact]
    public async Task Resolve_PerTenantConnectionInRealDatabase_ReturnsDecryptedCredential()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(
                ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, new ProviderCredential("enc:real-tenant-token"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var readCtx = new PaymentsDbContext(Options());
        var resolver = new PaymentProviderCredentialResolver(
            new PaymentProviderConnectionRepository(readCtx), new FakeEncryptionService(),
            ConfigWith("platform-fallback-token"), new FakeHostEnvironment(), NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("real-tenant-token", result.PlaintextCredential);
        Assert.False(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_NoConnectionRowInRealDatabase_FallsBackToPlatformConfig()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        await using var readCtx = new PaymentsDbContext(Options());
        var resolver = new PaymentProviderCredentialResolver(
            new PaymentProviderConnectionRepository(readCtx), new FakeEncryptionService(),
            ConfigWith("platform-fallback-token"), new FakeHostEnvironment(), NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("platform-fallback-token", result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }

    // #3668 — a LiqPay connection MUST be stored as the two-key JSON pair (LiqPayCredential.Encode), the
    // same shape ConnectPaymentProviderCommand's real callers (the settings UI, and now the demo seed) are
    // required to produce. A connection stored as a bare private-key string — the pre-#3392 legacy shape,
    // or a caller that regresses back to it — resolves with an empty PublicKey, which
    // GenerateLiqPayCheckoutHandler correctly refuses; this test pins the shape that must NOT regress.
    [Fact]
    public async Task Resolve_LiqPayConnectionEncodedAsTwoKeyPair_ReturnsBothKeys()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        var encoded = LiqPayCredential.Create("sandbox_private_abc", "sandbox_public_xyz").Encode();
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(
                ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, new ProviderCredential($"enc:{encoded}"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var readCtx = new PaymentsDbContext(Options());
        var resolver = new PaymentProviderCredentialResolver(
            new PaymentProviderConnectionRepository(readCtx), new FakeEncryptionService(),
            ConfigWith("platform-fallback-token"), new FakeHostEnvironment(), NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, CancellationToken.None);

        Assert.Equal("sandbox_private_abc", result.PlaintextCredential);
        Assert.Equal("sandbox_public_xyz", result.PublicKey);
        Assert.False(result.IsPlatformFallback);
    }

    // The regression this whole issue was about: a connection stored the OLD, wrong way (bare private-key
    // string, no Encode) resolves with an empty PublicKey — exactly what made demo-s10 look Connected while
    // checkout silently refused it.
    [Fact]
    public async Task Resolve_LiqPayConnectionStoredAsBareString_ResolvesWithNoPublicKey()
    {
        await using (var ctx = new PaymentsDbContext(Options()))
            await ctx.Database.MigrateAsync();

        var tenant = TenantId.New();
        await using (var ctx = new PaymentsDbContext(Options()))
        {
            var repo = new PaymentProviderConnectionRepository(ctx);
            var connection = PaymentProviderConnection.Connect(
                ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, new ProviderCredential("enc:sandbox_demo_s10_private_key"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var readCtx = new PaymentsDbContext(Options());
        var resolver = new PaymentProviderCredentialResolver(
            new PaymentProviderConnectionRepository(readCtx), new FakeEncryptionService(),
            ConfigWith("platform-fallback-token"), new FakeHostEnvironment(), NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, CancellationToken.None);

        Assert.Equal("sandbox_demo_s10_private_key", result.PlaintextCredential);
        Assert.Equal(string.Empty, result.PublicKey);
    }
}
