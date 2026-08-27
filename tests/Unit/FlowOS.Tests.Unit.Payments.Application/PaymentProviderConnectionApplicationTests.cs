using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakePaymentProviderConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly List<PaymentProviderConnection> _store = [];
    public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Owner == owner && c.Provider == provider));
    public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>(_store.Where(c => c.Owner == owner).ToList());
    public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) { _store.Add(connection); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, ConnectionOwner owner) => $"enc:{owner.Id}:{plaintext}";
    public string Decrypt(string ciphertext, ConnectionOwner owner) => ciphertext.Replace($"enc:{owner.Id}:", string.Empty);
}

file sealed class FakePaymentRepository : IPaymentRepository
{
    // Uniform default applied to every provider unless overridden per-provider below — keeps existing
    // single-provider tests unchanged while letting cross-provider isolation tests diverge the two.
    public int PendingCount { get; set; }
    public Dictionary<PaymentProvider, int> PendingCountByProvider { get; } = [];
    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct) => Task.FromResult<Payment?>(null);
    public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct) => Task.FromResult<Payment?>(null);
    public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct) => Task.FromResult<Payment?>(null);
    // #2479 — the «Оплати» cell's window; this fake holds no payments, so an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(status == PaymentStatus.Pending ? PendingCount : 0);
    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(status == PaymentStatus.Pending
            ? (PendingCountByProvider.TryGetValue(provider, out var count) ? count : PendingCount)
            : 0);
    public Task<int> CountPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(PendingCountByProvider.TryGetValue(provider, out var payeeCount) ? payeeCount : PendingCount);
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task AddAsync(Payment p, CancellationToken ct) => Task.CompletedTask;
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

public sealed class PaymentProviderConnectionApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid UserId = Guid.NewGuid();

    // ── ConnectPaymentProviderHandler ─────────────────────────────────────

    [Fact]
    public async Task Connect_NewProvider_CreatesConnectionWithEncryptedCredential()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "plaintext-token", null, UserId),
            CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.NotNull(connection);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection!.Status);
        Assert.NotEqual("plaintext-token", connection.CredentialRef.CipherText);
        Assert.Contains("plaintext-token", connection.CredentialRef.CipherText);
    }

    [Fact]
    public async Task Connect_AlreadyConnected_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var handler = new ConnectPaymentProviderHandler(repo, encryption);
        await handler.HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token-1", null, UserId),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token-2", null, UserId),
                CancellationToken.None));
    }

    [Fact]
    public async Task Connect_AfterDisconnect_Reconnects()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var connectHandler = new ConnectPaymentProviderHandler(repo, encryption);
        await connectHandler.HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token-1", null, UserId),
            CancellationToken.None);
        await new DisconnectPaymentProviderHandler(repo, new FakePaymentRepository()).HandleAsync(
            new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None);

        await connectHandler.HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token-2", null, UserId),
            CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection!.Status);
        Assert.Equal(2, connection.CredentialVersion);
    }

    // ── RotatePaymentProviderCredentialHandler ────────────────────────────

    [Fact]
    public async Task RotateCredential_UpdatesCiphertextAndIncrementsVersion()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "old-token", null, UserId),
            CancellationToken.None);

        await new RotatePaymentProviderCredentialHandler(repo, encryption, new FakePaymentRepository()).HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-token"),
            CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Contains("new-token", connection!.CredentialRef.CipherText);
        Assert.Equal(2, connection.CredentialVersion);
    }

    [Fact]
    public async Task RotateCredential_NotConnected_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotatePaymentProviderCredentialHandler(repo, encryption, new FakePaymentRepository()).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token"),
                CancellationToken.None));
    }

    // ── UpdatePayoutDestinationHandler ────────────────────────────────────

    [Fact]
    public async Task UpdatePayoutDestination_SetsDestination()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token", null, UserId),
            CancellationToken.None);

        await new UpdatePayoutDestinationHandler(repo).HandleAsync(
            new UpdatePayoutDestinationCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank,
                new PayoutDestination("IBAN •• 4821", "ФОП Іванов")), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal("IBAN •• 4821", connection!.PayoutDestination!.Value.MaskedAccountDisplay);
    }

    // ── DisconnectPaymentProviderHandler ──────────────────────────────────

    [Fact]
    public async Task Disconnect_Idempotent_RepeatCallSucceeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token", null, UserId),
            CancellationToken.None);

        var disconnectHandler = new DisconnectPaymentProviderHandler(repo, new FakePaymentRepository());
        await disconnectHandler.HandleAsync(new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None);
        await disconnectHandler.HandleAsync(new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, connection!.Status);
    }

    [Fact]
    public async Task Disconnect_NeverConnected_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DisconnectPaymentProviderHandler(repo, new FakePaymentRepository()).HandleAsync(
                new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None));
    }

    // ── INV-PAY-012: disconnect/rotate blocked while a Pending payment exists ─

    [Fact]
    public async Task Disconnect_PendingPaymentExists_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 1 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new DisconnectPaymentProviderHandler(repo, payments).HandleAsync(
                new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None));

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection!.Status);
    }

    [Fact]
    public async Task Disconnect_NoPendingPayments_Succeeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 0 };
        await new DisconnectPaymentProviderHandler(repo, payments).HandleAsync(
            new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, connection!.Status);
    }

    [Fact]
    public async Task RotateCredential_PendingPaymentExists_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "old-token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 1 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-token"),
                CancellationToken.None));

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(1, connection!.CredentialVersion);
    }

    // #4073 — a Pending payment under a DIFFERENT provider has no dependency on the credential being
    // rotated/disconnected and must not block it: it was tenant-wide before, blocking any provider's
    // rotate/disconnect on any other provider's in-flight payment.

    [Fact]
    public async Task Disconnect_PendingPaymentOnDifferentProvider_Succeeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCountByProvider = { [PaymentProvider.LiqPay] = 1 } };

        await new DisconnectPaymentProviderHandler(repo, payments).HandleAsync(
            new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, connection!.Status);
    }

    [Fact]
    public async Task RotateCredential_PendingPaymentOnDifferentProvider_Succeeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "old-token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCountByProvider = { [PaymentProvider.PrivatBankTerminal] = 1 } };

        await new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "new-token"),
            CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(2, connection!.CredentialVersion);
    }

    // ── Queries ────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetConnections_ReturnsDtoWithoutPlaintextOrCiphertext()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank, "secret-token", null, UserId),
            CancellationToken.None);

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo).HandleAsync(
            new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(Tenant)), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal("Monobank", dto.Provider);
        Assert.DoesNotContain("secret-token", dto.ToString());
    }

    [Fact]
    public async Task GetConnection_NotFound_ReturnsNull()
    {
        var repo = new FakePaymentProviderConnectionRepository();

        var result = await new GetPaymentProviderConnectionQueryHandler(repo).HandleAsync(
            new GetPaymentProviderConnectionQuery(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay), CancellationToken.None);

        Assert.Null(result);
    }
    // #4545 pinned this as a KNOWN HOLE and #4544 closed it — the test is kept, inverted, rather than
    // deleted, because the hole and its closing are the same fact read from two sides.
    //
    // INV-PAY-012 refuses a rotate/disconnect while a payment is in flight, since the callback resolves
    // the credential fresh at verification time. It used to count PAYMENTS by tenant, and a Payment is
    // tenant-owned — so a practitioner-owned connection skipped the guard entirely. That was correct only
    // while nothing routed money to a practitioner rail. #4544 routes money to one, so the guard now
    // counts by the order's PAYEE and a practitioner's credential is protected exactly like a studio's.
    [Fact]
    public async Task APractitionerOwnedConnection_IsRefusedARotateWhileItsOwnPaymentIsInFlight()
    {
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.New());
        var encryption = new FakeCredentialEncryptionService();
        var repo = new FakePaymentProviderConnectionRepository();

        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(practitioner, PaymentProvider.LiqPay, "token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 1 };

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
                new RotatePaymentProviderCredentialCommand(practitioner, PaymentProvider.LiqPay, "rotated"),
                CancellationToken.None));

        Assert.Equal("payment.provider_disconnect_blocked_pending_payments", refusal.Message);

        var connection = await repo.FindAsync(practitioner, PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(1, connection!.CredentialVersion);
    }

    // The other half, and the reason the guard could not simply be widened to "any pending payment in
    // this tenant": with nothing in flight ON THIS RAIL the rotation must still go through. A guard that
    // refuses when it cannot tell is how a studio ends up unable to rotate a leaked secret.
    [Fact]
    public async Task APractitionerOwnedConnection_RotatesFreelyWhenNothingIsInFlightOnItsRail()
    {
        var practitioner = ConnectionOwner.Practitioner(PlatformActorId.New());
        var encryption = new FakeCredentialEncryptionService();
        var repo = new FakePaymentProviderConnectionRepository();

        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(practitioner, PaymentProvider.LiqPay, "token", null, UserId),
            CancellationToken.None);

        await new RotatePaymentProviderCredentialHandler(repo, encryption, new FakePaymentRepository { PendingCount = 0 })
            .HandleAsync(
                new RotatePaymentProviderCredentialCommand(practitioner, PaymentProvider.LiqPay, "rotated"),
                CancellationToken.None);

        var connection = await repo.FindAsync(practitioner, PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(2, connection!.CredentialVersion);
    }
}
