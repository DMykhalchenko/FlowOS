using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #3906 — #3881 replaced the demo tenants' LiqPay placeholder, and on staging it changed nothing: the
// credential is connected in the seeds' create-once half, so the new value reached only databases that do
// not have those tenants. The top-up written to fix that went through `ConnectPaymentProviderHandler`,
// whose `Reconnect` REFUSES an already-Connected row — it threw on every boot, and the tenant kept the old
// key while the seed log carried the only trace.
//
// So these tests are written against the state the live tenant is actually in — Connected, with the
// retired key — rather than a fresh one, because that is the state both handler paths could not act on.
public class DemoPlaceholderCredentialTests
{
    private const string RetiredPublicKey = "sandbox_demo_stand_public_key";
    private static readonly TenantId Tenant = new(Guid.NewGuid());

    [Fact]
    public async Task AConnectedTenantOnTheRetiredKey_IsRotated_NotRefused()
    {
        var connection = ConnectedWith(LiqPayCredential.Create("sandbox_demo_stand_private_key", RetiredPublicKey));
        var services = Services(connection, RetiredPublicKey);

        await DemoPlaceholderCredential.ReplaceRetiredAsync(services, Tenant, RetiredPublicKey, "demo_stand", CancellationToken.None);

        var stored = LiqPayCredential.Decode(Fake.Decode(connection.CredentialRef.CipherText));
        Assert.True(LiqPayCredential.IsPlaceholderKey(stored.PublicKey));
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection.Status);
    }

    // The guard that keeps this out of a human's way: someone connecting real sandbox keys to a demo
    // tenant to walk a live checkout must not have them overwritten on the next boot.
    [Fact]
    public async Task AKeyThisSeedDidNotWrite_IsLeftAlone()
    {
        var realish = LiqPayCredential.Create("sandbox_i00000000_private", "sandbox_i00000000");
        var connection = ConnectedWith(realish);
        var services = Services(connection, "sandbox_i00000000");

        await DemoPlaceholderCredential.ReplaceRetiredAsync(services, Tenant, RetiredPublicKey, "demo_stand", CancellationToken.None);

        var stored = LiqPayCredential.Decode(Fake.Decode(connection.CredentialRef.CipherText));
        Assert.Equal("sandbox_i00000000", stored.PublicKey);
        Assert.False(LiqPayCredential.IsPlaceholderKey(stored.PublicKey));
    }

    [Fact]
    public async Task ATenantWithNoConnection_IsNotAFailure()
    {
        var services = Services(connection: null, resolvedPublicKey: null, resolverThrows: true);

        await DemoPlaceholderCredential.ReplaceRetiredAsync(services, Tenant, RetiredPublicKey, "demo_stand", CancellationToken.None);
    }

    private static PaymentProviderConnection ConnectedWith(LiqPayCredential credential)
        => PaymentProviderConnection.Connect(
            Tenant, PaymentProvider.LiqPay, new ProviderCredential(Fake.Encode(credential.Encode())),
            new PayoutDestination("IBAN •• 0000", "ФОП Демо"), Guid.NewGuid(), DateTimeOffset.UtcNow);

    private static IServiceProvider Services(
        PaymentProviderConnection? connection, string? resolvedPublicKey, bool resolverThrows = false)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IPaymentProviderCredentialResolver>(new FakeResolver(resolvedPublicKey, resolverThrows));
        services.AddSingleton<IPaymentProviderConnectionRepository>(new FakeConnections(connection));
        services.AddSingleton<ICredentialEncryptionService>(new FakeEncryption());
        services.AddLogging();
        return services.BuildServiceProvider();
    }

    // A reversible stand-in for the real encryption, so a test can read back what was stored.
    private static class Fake
    {
        public static string Encode(string plaintext) => "enc:" + plaintext;
        public static string Decode(string ciphertext) => ciphertext["enc:".Length..];
    }

    private sealed class FakeEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, TenantId tenantId) => Fake.Encode(plaintext);
        public string Decrypt(string ciphertext, TenantId tenantId) => Fake.Decode(ciphertext);
    }

    private sealed class FakeResolver(string? publicKey, bool throws) : IPaymentProviderCredentialResolver
    {
        public Task<ResolvedProviderCredential> ResolveAsync(TenantId tenantId, PaymentProvider provider, CancellationToken ct)
            => throws
                ? throw new InvalidOperationException("payment.provider_not_connected")
                : Task.FromResult(new ResolvedProviderCredential("priv", IsPlatformFallback: false, PublicKey: publicKey));
    }

    private sealed class FakeConnections(PaymentProviderConnection? connection) : IPaymentProviderConnectionRepository
    {
        public Task<PaymentProviderConnection?> FindAsync(TenantId tenantId, PaymentProvider provider, CancellationToken ct)
            => Task.FromResult(connection);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<PaymentProviderConnection>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
