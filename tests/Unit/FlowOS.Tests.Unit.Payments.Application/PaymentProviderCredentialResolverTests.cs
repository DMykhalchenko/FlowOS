using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly List<PaymentProviderConnection> _store = [];
    public void Seed(PaymentProviderConnection connection) => _store.Add(connection);
    public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Owner == owner && c.Provider == provider));
    public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>(_store.Where(c => c.Owner == owner).ToList());
    public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) { _store.Add(connection); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext.Replace("enc:", string.Empty);
}

file sealed class FakeHostEnvironment : IHostEnvironment
{
    public FakeHostEnvironment(string environmentName) => EnvironmentName = environmentName;
    public string EnvironmentName { get; set; }
    public string ApplicationName { get; set; } = "FlowOS.Tests";
    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
    // Unused by IsDevelopment()/the resolver — never read in these tests.
    public IFileProvider ContentRootFileProvider { get; set; } = null!;
}

public sealed class PaymentProviderCredentialResolverTests
{
    private static IConfiguration ConfigWith(string? monoToken = null, string? liqPayKey = null, string? liqPayPublicKey = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Monobank:Token"] = monoToken,
            ["LiqPay:PrivateKey"] = liqPayKey,
            ["LiqPay:PublicKey"] = liqPayPublicKey,
        }).Build();

    private static PaymentProviderCredentialResolver Resolver(
        IPaymentProviderConnectionRepository connections, IConfiguration config, string environmentName = "Development") =>
        new(connections, new FakeEncryptionService(), config, new FakeHostEnvironment(environmentName),
            NullLogger<PaymentProviderCredentialResolver>.Instance);

    [Fact]
    public async Task Resolve_ConnectedTenant_ReturnsDecryptedPerTenantCredential()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();
        connections.Seed(PaymentProviderConnection.Connect(
            ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, new ProviderCredential("enc:tenant-token"), null, Guid.NewGuid(), DateTimeOffset.UtcNow));

        var resolver = Resolver(connections, ConfigWith(monoToken: "platform-fallback-token"));

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("tenant-token", result.PlaintextCredential);
        Assert.False(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_NoConnectionRow_InDevelopment_FallsBackToPlatformConfig()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = Resolver(connections, ConfigWith(monoToken: "platform-fallback-token"));

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("platform-fallback-token", result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }

    // #6406 — the monobank terminal's dev/demo fallback is its own key, carrying the encoded token + MT id the
    // tenant connection would store; before this the fallback switch threw payment.provider_not_supported.
    [Fact]
    public async Task Resolve_MonobankTerminal_NoConnectionRow_InDevelopment_FallsBackToItsOwnKey()
    {
        var encoded = MonobankTerminalCredential.Create("platform-token", "MT000001").Encode();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Monobank:Token"] = "online-token",
            ["MonobankTerminal:Credential"] = encoded,
        }).Build();

        var result = await Resolver(new FakeConnectionRepository(), config)
            .ResolveAsync(ConnectionOwner.Studio(TenantId.New()), PaymentProvider.MonobankTerminal, CancellationToken.None);

        Assert.Equal(encoded, result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_DisconnectedConnectionRow_ThrowsInsteadOfFallingBack()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();
        var connection = PaymentProviderConnection.Connect(
            ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, new ProviderCredential("enc:tenant-key"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
        connection.Disconnect(DateTimeOffset.UtcNow);
        connections.Seed(connection);

        var resolver = Resolver(connections, ConfigWith(liqPayKey: "platform-fallback-key"));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, CancellationToken.None));
    }

    // #3430 — the fallback's "not a real merchant" claim was previously only a log line and a code
    // comment; it is now enforced in the environments that actually reach real money. No per-tenant
    // connection in Staging or Production means refuse, never silently spend the platform-wide
    // credential as if it were the tenant's own merchant.
    [Theory]
    [InlineData("Staging")]
    [InlineData("Production")]
    public async Task Resolve_NoConnectionRow_InStagingOrProduction_ThrowsInsteadOfFallingBack(string environmentName)
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = Resolver(connections, ConfigWith(monoToken: "platform-fallback-token"), environmentName);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None));
        Assert.Equal("payment.provider_not_connected", ex.Message);
    }

    // #3430 — Demo and synthetic test-host environment names (e.g. WebApplicationFactory's default
    // "Test") are not Staging/Production, so they keep relying on the fallback exactly as Development
    // does — this is what PaymentWebhookEndpointTests' factory does, unseeded on purpose.
    [Theory]
    [InlineData("Demo")]
    [InlineData("Test")]
    public async Task Resolve_NoConnectionRow_InNonMerchantEnvironment_FallsBackToPlatformConfig(string environmentName)
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = Resolver(connections, ConfigWith(monoToken: "platform-fallback-token"), environmentName);

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("platform-fallback-token", result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }

    // The public key is only needed to build a checkout form; webhook signature verification (the
    // production LiqPay flow this fallback backs) uses the private key alone, so an unset PublicKey is
    // not a misconfiguration to reject here — PaymentWebhookEndpointTests relies on exactly this shape.
    [Fact]
    public async Task Resolve_LiqPayFallback_PrivateKeyWithoutPublicKey_ReturnsPrivateKeyWithNullPublicKey()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = Resolver(connections, ConfigWith(liqPayKey: "platform-private-key"));

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, CancellationToken.None);

        Assert.Equal("platform-private-key", result.PlaintextCredential);
        Assert.Null(result.PublicKey);
        Assert.True(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_LiqPayFallback_BothKeysSet_ReturnsThePair()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = Resolver(connections, ConfigWith(liqPayKey: "platform-private-key", liqPayPublicKey: "platform-public-key"));

        var result = await resolver.ResolveAsync(ConnectionOwner.Studio(tenant), PaymentProvider.LiqPay, CancellationToken.None);

        Assert.Equal("platform-private-key", result.PlaintextCredential);
        Assert.Equal("platform-public-key", result.PublicKey);
        Assert.True(result.IsPlatformFallback);
    }
}
