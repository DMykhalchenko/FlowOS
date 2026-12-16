using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using NSubstitute;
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

// #6427/DEC-151 point 8 — stands in for the real terminal/list round trip: resolves to a fixed id, or
// throws the same refusal IMonobankTerminalCredentialVerifier itself would for a rejected/ambiguous token.
file sealed class FakeMonobankTerminalCredentialVerifier : IMonobankTerminalCredentialVerifier
{
    private readonly string? _terminalId;
    private readonly string? _refusalCode;

    public FakeMonobankTerminalCredentialVerifier(string terminalId = "MT500001") => _terminalId = terminalId;
    private FakeMonobankTerminalCredentialVerifier(string? terminalId, string refusalCode) { _terminalId = terminalId; _refusalCode = refusalCode; }
    public static FakeMonobankTerminalCredentialVerifier Refusing(string errorCode) => new(null, errorCode);

    public string? LastMerchantToken { get; private set; }

    public Task<string> ResolveTerminalIdAsync(string merchantToken, CancellationToken cancellationToken)
    {
        LastMerchantToken = merchantToken;
        if (_refusalCode is not null)
            throw new InvalidOperationException(_refusalCode);
        return Task.FromResult(_terminalId!);
    }
}

file sealed class FakePaymentRepository : IPaymentRepository
{
    public void DiscardUnsaved() => throw new NotSupportedException();

    // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    // #6425 — Refund-kind sibling; unused by this fixture's tests.
    public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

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
    public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(status == PaymentStatus.Pending ? PendingCount : 0);
    public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(status == PaymentStatus.Pending
            ? (PendingCountByProvider.TryGetValue(provider, out var count) ? count : PendingCount)
            : 0);
    // #4601 — the rows that still block an UNPROVEN credential: the ones the provider itself acknowledged
    // (a Monobank invoice, a POS operation token) plus any refund attempt already dispatched to it. This
    // fake counts them rather than holding rows; the predicate itself is asserted against a real database
    // in BlockingPendingCountPersistenceTests, which is where a fake cannot speak.
    public int AcknowledgedPendingCount { get; set; }
    public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
        => Task.FromResult(credentialProven
            ? (PendingCountByProvider.TryGetValue(provider, out var payeeCount) ? payeeCount : PendingCount)
            : AcknowledgedPendingCount);
    public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct) => throw new NotSupportedException();
    public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);
    public Task AddAsync(Payment p, CancellationToken ct) => Task.CompletedTask;
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

    // #4612 — the fake commits for real, so it answers true. The FALSE path (the order-id index
    // refusing a concurrent duplicate) is a PostgreSQL fact and is proved against a real database,
    // not here; a fake that could return false on demand would only ever prove the handler reads
    // the bool it was handed.
    public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
    public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct) => Task.FromResult(true);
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

        // #4601 — the guard only speaks for a credential the provider has demonstrably accepted; that is
        // what makes a Pending row evidence of money in flight rather than of an attempt refused at the door.
        await MarkVerifiedAsync(repo, ConnectionOwner.Studio(Tenant), PaymentProvider.Monobank);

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

        await MarkVerifiedAsync(repo, ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay);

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

    // #6427 — the query handler is the only place that decodes the MonobankTerminal credential to project
    // the id, and it must decode ONLY the id, never the token, into anything the DTO carries.
    [Fact]
    public async Task GetConnections_MonobankTerminal_ProjectsTerminalId_ButNeverTheToken()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectMonobankTerminalHandler(repo, encryption, new FakeMonobankTerminalCredentialVerifier("MT500001")).HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "secret-token", UserId), CancellationToken.None);

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo, encryption).HandleAsync(
            new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(Tenant)), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal("MT500001", dto.TerminalId);
        Assert.DoesNotContain("secret-token", dto.ToString());
    }

    // #6668 — the handler is the only read that opens a stored credential, so it is where a seeded DEMO
    // placeholder (#3881) becomes a flag the booking surfaces can act on. The control is the real key beside it.
    [Theory]
    [InlineData("flowos_placeholder_demo_public", true)]
    [InlineData("i12345678901", false)]
    public async Task GetConnections_LiqPay_FlagsOnlyADeclaredPlaceholderCredential(string publicKey, bool expectedDemo)
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(
                ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay,
                FlowOS.Modules.Payments.Domain.ValueObjects.LiqPayCredential.Create("private-secret", publicKey).Encode(), null, UserId),
            CancellationToken.None);

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo, encryption).HandleAsync(
            new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(Tenant)), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal(expectedDemo, dto.IsDemoPlaceholder);
        Assert.DoesNotContain("private-secret", dto.ToString());
    }

    // #10997 — a test key says so by itself; an ordinary key says nothing until the provider has answered with its test status.
    [Theory]
    [InlineData("sandbox_i00000000", false, true)]
    [InlineData("i12345678901", false, false)]
    [InlineData("i12345678901", true, true)]
    public async Task GetConnections_LiqPay_SaysTestModeOnATestKeyOrASeenSandboxAnswer(string publicKey, bool sandboxSeen, bool expected)
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var studio = ConnectionOwner.Studio(Tenant);
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(
                studio, PaymentProvider.LiqPay,
                FlowOS.Modules.Payments.Domain.ValueObjects.LiqPayCredential.Create("private-secret", publicKey).Encode(), null, UserId),
            CancellationToken.None);
        if (sandboxSeen)
            (await repo.FindAsync(studio, PaymentProvider.LiqPay, CancellationToken.None))!
                .RecordProviderMode(testMode: true, new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo, encryption).HandleAsync(
            new GetPaymentProviderConnectionsQuery(studio), CancellationToken.None);

        Assert.Equal(expected, Assert.Single(result).IsTestMode);
    }

    // #10997 — a credential this server cannot decrypt (a lost key ring) leaves the row readable instead of taking the settings screen down.
    [Fact]
    public async Task GetConnections_LiqPay_AnUnreadableCredential_StillListsTheConnection()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var studio = ConnectionOwner.Studio(Tenant);
        await new ConnectPaymentProviderHandler(repo, new FakeCredentialEncryptionService()).HandleAsync(
            new ConnectPaymentProviderCommand(
                studio, PaymentProvider.LiqPay,
                FlowOS.Modules.Payments.Domain.ValueObjects.LiqPayCredential.Create("private-secret", "i12345678901").Encode(), null, UserId),
            CancellationToken.None);
        var unreadable = Substitute.For<FlowOS.Modules.Payments.Application.Security.ICredentialEncryptionService>();
        unreadable.Decrypt(default!, default).ReturnsForAnyArgs<string>(_ => throw new System.Security.Cryptography.CryptographicException());

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo, unreadable).HandleAsync(
            new GetPaymentProviderConnectionsQuery(studio), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Equal("Connected", dto.Status);
        Assert.False(dto.IsTestMode);
    }

    // Without an encryption service (the couple of manual constructions that predate #6427) the handler
    // degrades to no id rather than throwing — every OTHER field is unaffected.
    [Fact]
    public async Task GetConnections_MonobankTerminal_WithNoEncryptionService_OmitsTerminalId()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectMonobankTerminalHandler(repo, encryption, new FakeMonobankTerminalCredentialVerifier("MT500001")).HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "secret-token", UserId), CancellationToken.None);

        var result = await new GetPaymentProviderConnectionsQueryHandler(repo).HandleAsync(
            new GetPaymentProviderConnectionsQuery(ConnectionOwner.Studio(Tenant)), CancellationToken.None);

        var dto = Assert.Single(result);
        Assert.Null(dto.TerminalId);
        Assert.Equal("Connected", dto.Status);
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

        await MarkVerifiedAsync(repo, practitioner, PaymentProvider.LiqPay);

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

    // The provider's own acceptance of the stored credential — an inbound callback whose signature
    // validated, or an API call it took (ProcessLiqPayCallbackHandler / CreateMonobankInvoiceHandler
    // stamp it in production).
    private static async Task MarkVerifiedAsync(
        IPaymentProviderConnectionRepository repo, ConnectionOwner owner, PaymentProvider provider)
    {
        var connection = await repo.FindAsync(owner, provider, CancellationToken.None);
        connection!.MarkVerified(DateTimeOffset.UtcNow);
    }

    // ── #4601: a credential the provider never accepted holds no lock ──────
    //
    // Live on staging 2026-08-27: a LiqPay key pair LiqPay does not recognise. The checkout form is
    // generated (and the Pending row written) BEFORE LiqPay sees anything, so every attempt stranded a row
    // that never carried a hryvnia, and the 24h expiry TTL then held the host out of the one screen that
    // fixes the key — «Не можна змінити, поки триває оплата» on the credential that is itself the fault.

    [Fact]
    public async Task RotateCredential_UnverifiedCredentialWithStrandedLiqPayAttempts_Succeeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "rejected-key", null, UserId),
            CancellationToken.None);

        // Two Pending rows, none of them acknowledged by LiqPay — the shape the staging run produced.
        var payments = new FakePaymentRepository { PendingCount = 2, AcknowledgedPendingCount = 0 };

        await new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
            new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "working-key"),
            CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(2, connection!.CredentialVersion);
    }

    [Fact]
    public async Task Disconnect_UnverifiedCredentialWithStrandedLiqPayAttempts_Succeeds()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "rejected-key", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 2, AcknowledgedPendingCount = 0 };

        await new DisconnectPaymentProviderHandler(repo, payments).HandleAsync(
            new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Disconnected, connection!.Status);
    }

    // The half that keeps the relief honest: a charge the PROVIDER acknowledged — a Monobank invoice it
    // minted, a POS token it issued — is money in flight whether or not a callback has ever validated
    // against this credential, and still refuses. Without this, "unverified" would read as "unguarded".
    [Fact]
    public async Task RotateCredential_UnverifiedCredentialWithAProviderAcknowledgedCharge_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, "token", null, UserId),
            CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 1, AcknowledgedPendingCount = 1 };

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, "new-token"),
                CancellationToken.None));

        Assert.Equal("payment.provider_disconnect_blocked_pending_payments", refusal.Message);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.PrivatBankTerminal, CancellationToken.None);
        Assert.Equal(1, connection!.CredentialVersion);
    }

    // And the guard RE-ARMS the moment the provider proves it took something: the same stranded-looking
    // Pending count blocks again once a callback has validated against this credential.
    [Fact]
    public async Task RotateCredential_VerifiedCredentialWithPendingAttempts_ThrowsAgain()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectPaymentProviderHandler(repo, encryption).HandleAsync(
            new ConnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "working-key", null, UserId),
            CancellationToken.None);

        await MarkVerifiedAsync(repo, ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay);

        var payments = new FakePaymentRepository { PendingCount = 1, AcknowledgedPendingCount = 0 };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotatePaymentProviderCredentialHandler(repo, encryption, payments).HandleAsync(
                new RotatePaymentProviderCredentialCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, "another-key"),
                CancellationToken.None));

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.LiqPay, CancellationToken.None);
        Assert.Equal(1, connection!.CredentialVersion);
    }

    // ── ConnectMonobankTerminalHandler / RotateMonobankTerminalCredentialHandler (#6427/DEC-151 point 8) ──

    [Fact]
    public async Task ConnectMonobankTerminal_NewConnection_StoresResolvedTerminalId_AndStampsVerified()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var verifier = new FakeMonobankTerminalCredentialVerifier("MT500001");

        await new ConnectMonobankTerminalHandler(repo, encryption, verifier).HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "uXtoken", UserId), CancellationToken.None);

        Assert.Equal("uXtoken", verifier.LastMerchantToken);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None);
        Assert.NotNull(connection);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection!.Status);
        Assert.NotNull(connection.LastVerifiedAt);
        // The stored credential decrypts to BOTH the token and the resolved id — never typed, never the
        // token, matching what the connected-state DTO's TerminalId reads back (INV-PAY-010).
        var decoded = MonobankTerminalCredential.Decode(encryption.Decrypt(connection.CredentialRef.CipherText, connection.Owner));
        Assert.Equal("uXtoken", decoded.MerchantToken);
        Assert.Equal("MT500001", decoded.TerminalId);
    }

    [Fact]
    public async Task ConnectMonobankTerminal_TokenRejected_ConnectsNothing()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var verifier = FakeMonobankTerminalCredentialVerifier.Refusing("payment.monobank_terminal_token_rejected");

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ConnectMonobankTerminalHandler(repo, encryption, verifier).HandleAsync(
                new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "bad-token", UserId), CancellationToken.None));

        Assert.Equal("payment.monobank_terminal_token_rejected", refusal.Message);
        Assert.Null(await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None));
    }

    [Fact]
    public async Task ConnectMonobankTerminal_AfterDisconnect_Reconnects()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var connectHandler = new ConnectMonobankTerminalHandler(repo, encryption, new FakeMonobankTerminalCredentialVerifier("MT500001"));
        await connectHandler.HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "token-1", UserId), CancellationToken.None);
        await new DisconnectPaymentProviderHandler(repo, new FakePaymentRepository()).HandleAsync(
            new DisconnectPaymentProviderCommand(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal), CancellationToken.None);

        await connectHandler.HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "token-2", UserId), CancellationToken.None);

        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None);
        Assert.Equal(PaymentProviderConnectionStatus.Connected, connection!.Status);
        Assert.Equal(2, connection.CredentialVersion);
        Assert.NotNull(connection.LastVerifiedAt);
    }

    [Fact]
    public async Task RotateMonobankTerminal_UpdatesCredential_AndReStampsVerified()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectMonobankTerminalHandler(repo, encryption, new FakeMonobankTerminalCredentialVerifier("MT500001")).HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "old-token", UserId), CancellationToken.None);

        var rotateVerifier = new FakeMonobankTerminalCredentialVerifier("MT999999");
        await new RotateMonobankTerminalCredentialHandler(repo, encryption, rotateVerifier, new FakePaymentRepository()).HandleAsync(
            new RotateMonobankTerminalCredentialCommand(ConnectionOwner.Studio(Tenant), "new-token"), CancellationToken.None);

        Assert.Equal("new-token", rotateVerifier.LastMerchantToken);
        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None);
        Assert.Equal(2, connection!.CredentialVersion);
        Assert.NotNull(connection.LastVerifiedAt);
        var decoded = MonobankTerminalCredential.Decode(encryption.Decrypt(connection.CredentialRef.CipherText, connection.Owner));
        Assert.Equal("new-token", decoded.MerchantToken);
        Assert.Equal("MT999999", decoded.TerminalId);
    }

    [Fact]
    public async Task RotateMonobankTerminal_NotConnected_Throws()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        var verifier = new FakeMonobankTerminalCredentialVerifier();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotateMonobankTerminalCredentialHandler(repo, encryption, verifier, new FakePaymentRepository()).HandleAsync(
                new RotateMonobankTerminalCredentialCommand(ConnectionOwner.Studio(Tenant), "token"), CancellationToken.None));

        // The connection lookup itself refuses first — the token is never even sent to monobank for a rail
        // that was never connected.
        Assert.Null(verifier.LastMerchantToken);
    }

    // INV-PAY-012, same guard as the generic rail's rotate path (RotateCredential_PendingPaymentExists_Throws).
    [Fact]
    public async Task RotateMonobankTerminal_PendingPaymentExists_Throws_AndNeverCallsTerminalList()
    {
        var repo = new FakePaymentProviderConnectionRepository();
        var encryption = new FakeCredentialEncryptionService();
        await new ConnectMonobankTerminalHandler(repo, encryption, new FakeMonobankTerminalCredentialVerifier("MT500001")).HandleAsync(
            new ConnectMonobankTerminalCommand(ConnectionOwner.Studio(Tenant), "token", UserId), CancellationToken.None);

        var payments = new FakePaymentRepository { PendingCount = 1 };
        var verifier = new FakeMonobankTerminalCredentialVerifier("MT999999");

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RotateMonobankTerminalCredentialHandler(repo, encryption, verifier, payments).HandleAsync(
                new RotateMonobankTerminalCredentialCommand(ConnectionOwner.Studio(Tenant), "new-token"), CancellationToken.None));

        // The guard runs BEFORE terminal/list — a blocked rotate must not spend the studio's rate limit on
        // a call whose result will be refused anyway.
        Assert.Null(verifier.LastMerchantToken);
        var connection = await repo.FindAsync(ConnectionOwner.Studio(Tenant), PaymentProvider.MonobankTerminal, CancellationToken.None);
        Assert.Equal(1, connection!.CredentialVersion);
    }
}
