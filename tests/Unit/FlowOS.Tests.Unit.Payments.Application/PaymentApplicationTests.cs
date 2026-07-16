using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

file sealed class FakePaymentProviderCredentialResolver : IPaymentProviderCredentialResolver
{
    public string Credential { get; set; } = "fake-credential";
    public Task<ResolvedProviderCredential> ResolveAsync(TenantId tenantId, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(new ResolvedProviderCredential(Credential, IsPlatformFallback: false));
}

file sealed class FakePaymentRepository : IPaymentRepository
{
    private readonly List<Payment> _store = [];
    public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));
    public Task<Payment?> FindByOrderIdAsync(TenantId tenantId, string orderId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.TenantId == tenantId && p.OrderId == orderId));
    public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(p => p.MonobankInvoiceId == invoiceId));
    // #2479 — the «Оплати» cell's window; this fake holds no payments, so an empty span is the honest answer.
    public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>([]);

    public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<Payment>>(_store.Where(p => p.TenantId == tenantId
            && (status == null || p.Status == status)).Skip(skip).Take(take).ToList());
    public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct)
        => Task.FromResult(_store.Count(p => p.TenantId == tenantId && (status == null || p.Status == status)));
    public Task AddAsync(Payment p, CancellationToken ct) { _store.Add(p); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMonobankApiClient : IMonobankApiClient
{
    public string InvoiceId { get; set; } = "inv_fake";
    public string PageUrl { get; set; } = "https://pay.monobank.ua/inv_fake";
    public Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken ct)
        => Task.FromResult((InvoiceId, PageUrl));
}

file sealed class FakeStoredPaymentMethodRepository : IStoredPaymentMethodRepository
{
    public List<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod> Store { get; } = [];
    public Task<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod?> FindAsync(
        StoredPaymentMethodId id, TenantId tenantId, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(m => m.Id == id && m.TenantId == tenantId));
    public Task<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod?> FindActiveByTokenHashAsync(
        TenantId tenantId, PaymentClientId clientId, PaymentProvider provider, string tokenHash, CancellationToken ct)
        => Task.FromResult(Store.FirstOrDefault(m =>
            m.TenantId == tenantId && m.ClientId == clientId && m.Provider == provider
            && m.TokenHash == tokenHash && m.Status == FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethodStatus.Active));
    public Task<IReadOnlyList<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod>> GetByClientAsync(
        TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod>>(
            Store.Where(m => m.TenantId == tenantId && m.ClientId == clientId).ToList());
    public Task<bool> TryAddAsync(FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethod method, CancellationToken ct)
    {
        Store.Add(method);
        return Task.FromResult(true);
    }
    public Task<bool> HasActiveMethodAsync(TenantId tenantId, PaymentClientId clientId, CancellationToken ct)
        => Task.FromResult(Store.Any(m => m.TenantId == tenantId && m.ClientId == clientId
            && m.Status == FlowOS.Modules.Payments.Domain.Aggregates.StoredPaymentMethodStatus.Active));
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

file sealed class FakeMonobankSignatureService : IMonobankSignatureService
{
    public bool NextVerifyResult { get; set; } = true;
    public bool VerifySignature(string body, string xSignBase64) => NextVerifyResult;
}

file sealed class FakeSignatureService : ILiqPaySignatureService
{
    public bool NextVerifyResult { get; set; } = true;
    public string ComputeSignature(string data, string privateKey) => "sig_" + data;
    public bool VerifySignature(string data, string signature, string privateKey) => NextVerifyResult;
    public string EncodeData(object payload) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload, new System.Text.Json.JsonSerializerOptions
        {
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        })));
}

file sealed class FakeCredentialEncryptionService : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, TenantId tenantId) => "enc:" + plaintext;
    public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext["enc:".Length..];
}

file sealed class FakeProviderTokenHasher : IProviderTokenHasher
{
    public string Hash(string token) => "hash:" + token;
}

file sealed class CapturingLogger<T> : Microsoft.Extensions.Logging.ILogger<T>
{
    public List<(Microsoft.Extensions.Logging.LogLevel Level, string Message)> Entries { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
    public void Log<TState>(
        Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId,
        TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        => Entries.Add((logLevel, formatter(state, exception)));
}

public sealed class PaymentApplicationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PaymentClientId Client = new(Guid.NewGuid());

    // ── GenerateLiqPayCheckoutHandler ─────────────────────────────────────

    [Fact]
    public async Task GenerateCheckout_ValidInput_ReturnDataAndSignature()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-1", 10000, "Membership", "https://cb", "https://ret"),
            CancellationToken.None);

        Assert.NotEmpty(result.Data);
        Assert.NotEmpty(result.Signature);
        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    // #2869 — the LiqPay payload offers the wallet methods so Apple Pay (apay) and Google Pay (gpay)
    // appear on a supported device, alongside card. The data is base64-encoded JSON, so decode and check.
    [Fact]
    public async Task GenerateCheckout_Payload_OffersAppleAndGooglePay()
    {
        var result = await new GenerateLiqPayCheckoutHandler(new FakePaymentRepository(), new FakeSignatureService(), new FakePaymentProviderCredentialResolver())
            .HandleAsync(new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-wallets", 10000, "Membership", "https://cb", "https://ret"), CancellationToken.None);

        var json = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        Assert.Contains("\"paytypes\"", json);
        Assert.Contains("apay", json);
        Assert.Contains("gpay", json);
    }

    [Fact]
    public async Task GenerateCheckout_DuplicateOrderId_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var handler = new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver());
        await handler.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-dup", 10000, "Plan", "https://cb", "https://ret"),
                CancellationToken.None));
    }

    // ── ProcessLiqPayCallbackHandler ──────────────────────────────────────

    [Fact]
    public async Task ProcessCallback_ValidSignature_Success_CompletesPayment()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();

        var checkout = await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-ok", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher())).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-ok", "success", null),
            CancellationToken.None);

        Assert.Equal("Completed", dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_InvalidSignature_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService { NextVerifyResult = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ProcessLiqPayCallbackHandler(repo, sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher())).HandleAsync(
                new ProcessLiqPayCallbackCommand(Tenant, "data", "bad_sig", "order-x", "success", null),
                CancellationToken.None));
    }

    [Fact]
    public async Task ProcessCallback_FailureStatus_MarksPaymentFailed()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-fail", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var dto = await new ProcessLiqPayCallbackHandler(repo, sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher())).HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-fail", "error", "3ds_verify"),
            CancellationToken.None);

        Assert.Equal("Failed", dto.Status);
    }

    [Fact]
    public async Task ProcessCallback_Duplicate_IsIdempotent()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-idem", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var handler = new ProcessLiqPayCallbackHandler(repo, sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()));
        var first = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);
        var second = await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(Tenant, "data", "sig", "order-idem", "success", null), CancellationToken.None);

        Assert.Equal("Completed", first.Status);
        Assert.Equal("Completed", second.Status);
    }

    [Fact]
    public async Task GenerateCheckout_SaveCard_UsesActionPayWithRecurringByToken_NeverSubscribe()
    {
        // #2296 correction — a card-on-file save must stay a one-off action:pay charge that also
        // requests a token (recurringbytoken:1); action:subscribe is LiqPay's scheduled recurring-
        // billing product and would silently enroll the payer in auto-charges they never agreed to.
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-savecard", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);

        var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        using var doc = System.Text.Json.JsonDocument.Parse(decoded);
        Assert.Equal("pay", doc.RootElement.GetProperty("action").GetString());
        Assert.Equal(1, doc.RootElement.GetProperty("recurringbytoken").GetInt32());
    }

    [Fact]
    public async Task GenerateCheckout_WithoutSaveCard_OmitsRecurringByToken()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        var result = await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-nosave", 10000, "Plan", "https://cb", "https://ret"),
            CancellationToken.None);

        var decoded = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(result.Data));
        using var doc = System.Text.Json.JsonDocument.Parse(decoded);
        Assert.Equal("pay", doc.RootElement.GetProperty("action").GetString());
        Assert.False(doc.RootElement.TryGetProperty("recurringbytoken", out _));
    }

    [Fact]
    public async Task ProcessCallback_RecurringByTokenWithCardToken_SavesStoredPaymentMethod()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeSignatureService();
        await new GenerateLiqPayCheckoutHandler(repo, sig, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, Client, "order-savecard-cb", 10000, "Plan", "https://cb", "https://ret", SaveCard: true),
            CancellationToken.None);

        var storedMethods = new FakeStoredPaymentMethodRepository();
        var handler = new ProcessLiqPayCallbackHandler(
            repo, sig, new FakePaymentProviderCredentialResolver(), new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher()));
        await handler.HandleAsync(
            new ProcessLiqPayCallbackCommand(
                Tenant, "data", "sig", "order-savecard-cb", "success", null,
                CardToken: "liqpay-token-1", CardMask: "473118*50", CardBrand: "visa"),
            CancellationToken.None);

        Assert.Single(storedMethods.Store);
        var saved = storedMethods.Store[0];
        Assert.Equal(Client, saved.ClientId);
        Assert.Equal("Visa", saved.Display.Brand);
        Assert.Equal("50", saved.Display.Last4);
        Assert.Null(saved.Display.ExpiryMonth);
    }

    // ── CreateMonobankInvoiceHandler ──────────────────────────────────────

    [Fact]
    public async Task CreateMonobankInvoice_ValidInput_ReturnsPageUrl()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var result = await new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-order-1", 10000, "Membership", "https://wh", "https://ret"),
            CancellationToken.None);

        Assert.Equal("https://pay.monobank.ua/inv_fake", result.PageUrl);
        Assert.Equal("inv_fake", result.InvoiceId);
        Assert.NotEqual(Guid.Empty, result.PaymentId);
    }

    [Fact]
    public async Task CreateMonobankInvoice_DuplicateOrderId_Throws()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        var handler = new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver());
        await handler.HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "mono-dup", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            handler.HandleAsync(
                new CreateMonobankInvoiceCommand(Tenant, Client, "mono-dup", 10000, "Plan", "https://wh", "https://ret"),
                CancellationToken.None));
    }

    // ── ProcessMonobankCallbackHandler ────────────────────────────────────

    [Fact]
    public async Task ProcessMonobankCallback_ValidSignature_Success_CompletesPayment()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient();
        await new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-ok", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_fake", "success", null, "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_fake"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, payment!.Status);
    }

    [Fact]
    public async Task ProcessMonobankCallback_InvalidSignature_Throws()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeMonobankSignatureService { NextVerifyResult = false };
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
                new ProcessMonobankCallbackCommand("inv_bad", "success", null, "{}", "bad"),
                CancellationToken.None));
    }

    [Fact]
    public async Task ProcessMonobankCallback_FailureStatus_MarksPaymentFailed()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_fail" };
        await new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-fail", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_fail", "failure", "decline", "{}", "sig"),
            CancellationToken.None);

        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_fail"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Failed, payment!.Status);
    }

    [Fact]
    public async Task ProcessMonobankCallback_UnknownInvoiceId_IsIgnored()
    {
        var repo = new FakePaymentRepository();
        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());

        // Must not throw — unknown invoiceId is silently ignored.
        await new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_unknown", "success", null, "{}", "sig"),
            CancellationToken.None);
    }

    [Fact]
    public async Task ProcessMonobankCallback_WalletCreated_SavesStoredPaymentMethod()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_wallet" };
        await new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-wallet", 10000, "Plan", "https://wh", "https://ret", SaveCard: true),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var storedMethods = new FakeStoredPaymentMethodRepository();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(storedMethods, new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        await new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, NullLogger<ProcessMonobankCallbackHandler>.Instance).HandleAsync(
            new ProcessMonobankCallbackCommand(
                "inv_wallet", Status: "", FailureCode: null, RawBody: "{}", XSignBase64: "sig",
                WalletCardToken: "wallet-token-1", WalletId: "wallet-1", WalletStatus: "created", WalletMaskedPan: "444403******1902"),
            CancellationToken.None);

        Assert.Single(storedMethods.Store);
        var saved = storedMethods.Store[0];
        Assert.Equal(Client, saved.ClientId);
        Assert.Equal(Tenant, saved.TenantId);
        Assert.Equal("Visa", saved.Display.Brand);
        Assert.Equal("1902", saved.Display.Last4);
        Assert.Null(saved.Display.ExpiryMonth);

        // A wallet-only webhook (empty Status) must not have touched the payment's own state.
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_wallet"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    // #2371 — an empty Status is legitimate only for a wallet-creation ping. A callback with neither a
    // payment status nor a wallet-created event is the genuinely-unexpected case; instead of silently
    // leaving the payment Pending it must be surfaced (logged), so a garbled/malformed webhook is visible.
    [Fact]
    public async Task ProcessMonobankCallback_EmptyStatusAndNoWallet_LogsWarning_AndLeavesPaymentPending()
    {
        var repo = new FakePaymentRepository();
        var api = new FakeMonobankApiClient { InvoiceId = "inv_unexpected" };
        await new CreateMonobankInvoiceHandler(repo, api, new FakePaymentProviderCredentialResolver()).HandleAsync(
            new CreateMonobankInvoiceCommand(Tenant, Client, "cb-unexpected", 10000, "Plan", "https://wh", "https://ret"),
            CancellationToken.None);

        var sig = new FakeMonobankSignatureService();
        var saveStoredPaymentMethod = new SaveStoredPaymentMethodHandler(new FakeStoredPaymentMethodRepository(), new FakeCredentialEncryptionService(), new FakeProviderTokenHasher());
        var logger = new CapturingLogger<ProcessMonobankCallbackHandler>();
        await new ProcessMonobankCallbackHandler(repo, sig, saveStoredPaymentMethod, logger).HandleAsync(
            new ProcessMonobankCallbackCommand("inv_unexpected", Status: "", FailureCode: null, RawBody: "{}", XSignBase64: "sig"),
            CancellationToken.None);

        Assert.Contains(logger.Entries, e => e.Level == Microsoft.Extensions.Logging.LogLevel.Warning);
        var payment = await repo.FindByMonobankInvoiceIdAsync(new MonobankInvoiceId("inv_unexpected"), CancellationToken.None);
        Assert.Equal(PaymentStatus.Pending, payment!.Status);
    }

    // ── LiqPaySignatureService unit tests ─────────────────────────────────

    [Fact]
    public void LiqPaySignature_ComputeAndVerify_RoundTrip()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();
        var data = service.EncodeData(new { order_id = "1", amount = "100.00" });
        var sig = service.ComputeSignature(data, "test_key");
        Assert.True(service.VerifySignature(data, sig, "test_key"));
    }

    [Fact]
    public void LiqPaySignature_TamperedData_FailsVerification()
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();
        var data = service.EncodeData(new { order_id = "1" });
        var sig = service.ComputeSignature(data, "test_key");
        Assert.False(service.VerifySignature("tampered_data", sig, "test_key"));
    }

    // #794: an unconfigured key must not throw at the call site outside of signing (the payments area
    // resolves and renders); signing fails only when actually attempted, with a typed domain error (not a raw 500).
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void LiqPaySignature_UnconfiguredKey_FailsOnSignOnly(string key)
    {
        var service = new FlowOS.Modules.Payments.Infrastructure.LiqPay.LiqPaySignatureService();

        // EncodeData needs no key, so it still works.
        var data = service.EncodeData(new { order_id = "1" });

        var ex = Assert.Throws<InvalidOperationException>(() => service.ComputeSignature(data, key));
        Assert.Equal(
            FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.Payment.LiqPayNotConfigured,
            ex.Message);
    }
}
