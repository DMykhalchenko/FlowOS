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
using Testcontainers.PostgreSql;
using Xunit;

namespace FlowOS.Tests.Integration.Payments.Domain;

file sealed class FakeEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.Replace("enc:", string.Empty);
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
public sealed class PaymentProviderCredentialResolverTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithDatabase("flowos_payments_resolver_test")
        .WithUsername("test")
        .WithPassword("test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();
    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    private DbContextOptions<PaymentsDbContext> Options() =>
        new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(_postgres.GetConnectionString())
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
                tenant, PaymentProvider.Monobank, new ProviderCredential("enc:real-tenant-token"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
            await repo.AddAsync(connection, CancellationToken.None);
            await repo.SaveChangesAsync(CancellationToken.None);
        }

        await using var readCtx = new PaymentsDbContext(Options());
        var resolver = new PaymentProviderCredentialResolver(
            new PaymentProviderConnectionRepository(readCtx), new FakeEncryptionService(),
            ConfigWith("platform-fallback-token"), new FakeHostEnvironment(), NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(tenant, PaymentProvider.Monobank, CancellationToken.None);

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

        var result = await resolver.ResolveAsync(tenant, PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("platform-fallback-token", result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }
}
