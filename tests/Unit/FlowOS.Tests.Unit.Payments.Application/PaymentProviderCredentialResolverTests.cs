using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakeConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly List<PaymentProviderConnection> _store = [];
    public void Seed(PaymentProviderConnection connection) => _store.Add(connection);
    public Task<PaymentProviderConnection?> FindAsync(TenantId tenantId, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Provider == provider));
    public Task<IReadOnlyList<PaymentProviderConnection>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>(_store.Where(c => c.TenantId == tenantId).ToList());
    public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) { _store.Add(connection); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.Replace("enc:", string.Empty);
}

public sealed class PaymentProviderCredentialResolverTests
{
    private static IConfiguration ConfigWith(string? monoToken = null, string? liqPayKey = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Monobank:Token"] = monoToken,
            ["LiqPay:PrivateKey"] = liqPayKey,
        }).Build();

    [Fact]
    public async Task Resolve_ConnectedTenant_ReturnsDecryptedPerTenantCredential()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();
        connections.Seed(PaymentProviderConnection.Connect(
            tenant, PaymentProvider.Monobank, new ProviderCredential("enc:tenant-token"), null, Guid.NewGuid(), DateTimeOffset.UtcNow));

        var resolver = new PaymentProviderCredentialResolver(
            connections, new FakeEncryptionService(), ConfigWith(monoToken: "platform-fallback-token"),
            NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(tenant, PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("tenant-token", result.PlaintextCredential);
        Assert.False(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_NoConnectionRow_FallsBackToPlatformConfig()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();

        var resolver = new PaymentProviderCredentialResolver(
            connections, new FakeEncryptionService(), ConfigWith(monoToken: "platform-fallback-token"),
            NullLogger<PaymentProviderCredentialResolver>.Instance);

        var result = await resolver.ResolveAsync(tenant, PaymentProvider.Monobank, CancellationToken.None);

        Assert.Equal("platform-fallback-token", result.PlaintextCredential);
        Assert.True(result.IsPlatformFallback);
    }

    [Fact]
    public async Task Resolve_DisconnectedConnectionRow_ThrowsInsteadOfFallingBack()
    {
        var tenant = TenantId.New();
        var connections = new FakeConnectionRepository();
        var connection = PaymentProviderConnection.Connect(
            tenant, PaymentProvider.LiqPay, new ProviderCredential("enc:tenant-key"), null, Guid.NewGuid(), DateTimeOffset.UtcNow);
        connection.Disconnect(DateTimeOffset.UtcNow);
        connections.Seed(connection);

        var resolver = new PaymentProviderCredentialResolver(
            connections, new FakeEncryptionService(), ConfigWith(liqPayKey: "platform-fallback-key"),
            NullLogger<PaymentProviderCredentialResolver>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            resolver.ResolveAsync(tenant, PaymentProvider.LiqPay, CancellationToken.None));
    }
}
