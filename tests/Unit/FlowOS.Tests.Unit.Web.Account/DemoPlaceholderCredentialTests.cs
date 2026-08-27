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

    // #3940 — DoD item 3: the seed cannot ASSERT a hand-connected key is safe (LiqPayCredential.cs's own
    // remarks rejected a shape/prefix check — `sandbox_` is one of LiqPay's own live modes, so a check
    // built on it risks clearing a real merchant key). What it CAN do honestly is say the one thing the
    // declared PlaceholderPrefix marker actually proves: this key is not the seed's own placeholder.
    // Written first, per review: a guard that cannot be seen to fire proves nothing about the quiet case.
    [Fact]
    public async Task AHandConnectedNonPlaceholderKey_LogsThatItCannotBeClassified()
    {
        var realish = LiqPayCredential.Create("sandbox_i00000000_private", "sandbox_i00000000");
        var connection = ConnectedWith(realish);
        var (services, log) = ServicesWithLogging(connection, "sandbox_i00000000");

        await DemoPlaceholderCredential.ReplaceRetiredAsync(services, Tenant, RetiredPublicKey, "demo_stand", CancellationToken.None);

        var entry = Assert.Single(log.Entries, e => e.Level == LogLevel.Warning);
        Assert.Contains(Tenant.Value.ToString(), entry.Message);
    }

    // The mirror case: a tenant already on the CURRENT declared placeholder is the ordinary state of
    // every boot against a fresh or already-fixed database. It must stay quiet — the warning above is
    // for a human-connected key, not for the seed's own steady state.
    [Fact]
    public async Task ATenantAlreadyOnTheDeclaredPlaceholder_LogsNoWarning()
    {
        var declared = LiqPayCredential.Placeholder("demo_stand");
        var connection = ConnectedWith(declared);
        var (services, log) = ServicesWithLogging(connection, declared.PublicKey);

        await DemoPlaceholderCredential.ReplaceRetiredAsync(services, Tenant, RetiredPublicKey, "demo_stand", CancellationToken.None);

        Assert.DoesNotContain(log.Entries, e => e.Level == LogLevel.Warning);
    }

    private static PaymentProviderConnection ConnectedWith(LiqPayCredential credential)
        => PaymentProviderConnection.Connect(
            ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, new ProviderCredential(Fake.Encode(credential.Encode())),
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

    // Separate from Services(...) above rather than adding an out-param to it: only the two #3940 tests
    // need to read what was logged, and the other three assert on stored state alone.
    private static (IServiceProvider Services, FakeLog Log) ServicesWithLogging(
        PaymentProviderConnection? connection, string? resolvedPublicKey)
    {
        var log = new FakeLog();
        var services = new ServiceCollection();
        services.AddSingleton<IPaymentProviderCredentialResolver>(new FakeResolver(resolvedPublicKey, throws: false));
        services.AddSingleton<IPaymentProviderConnectionRepository>(new FakeConnections(connection));
        services.AddSingleton<ICredentialEncryptionService>(new FakeEncryption());
        services.AddLogging(builder => builder.AddProvider(log));
        return (services.BuildServiceProvider(), log);
    }

    // A minimal recording ILoggerProvider — no mocking framework, per repo convention (real doubles only).
    private sealed class FakeLog : ILoggerProvider
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public ILogger CreateLogger(string categoryName) => new Logger(this);

        public void Dispose() { }

        private sealed class Logger(FakeLog owner) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter)
                => owner.Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    // A reversible stand-in for the real encryption, so a test can read back what was stored.
    private static class Fake
    {
        public static string Encode(string plaintext) => "enc:" + plaintext;
        public static string Decode(string ciphertext) => ciphertext["enc:".Length..];
    }

    private sealed class FakeEncryption : ICredentialEncryptionService
    {
        public string Encrypt(string plaintext, ConnectionOwner owner) => Fake.Encode(plaintext);
        public string Decrypt(string ciphertext, ConnectionOwner owner) => Fake.Decode(ciphertext);
    }

    private sealed class FakeResolver(string? publicKey, bool throws) : IPaymentProviderCredentialResolver
    {
        public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
            => throws
                ? throw new InvalidOperationException("payment.provider_not_connected")
                : Task.FromResult(new ResolvedProviderCredential("priv", IsPlatformFallback: false, PublicKey: publicKey));
    }

    private sealed class FakeConnections(PaymentProviderConnection? connection) : IPaymentProviderConnectionRepository
    {
        public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
            => Task.FromResult(connection);

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
