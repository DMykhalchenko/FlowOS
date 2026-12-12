// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

internal sealed class OnlineCheckoutConnectionRepository : IPaymentProviderConnectionRepository
{
    private readonly List<PaymentProviderConnection> _store = [];

    public void SeedConnected(ConnectionOwner owner, PaymentProvider provider) =>
        _store.Add(PaymentProviderConnection.Connect(
            owner, provider, new ProviderCredential("cipher"), payoutDestination: null,
            connectedByUserId: Guid.NewGuid(), now: DateTimeOffset.UtcNow));

    public Task<PaymentProviderConnection?> FindAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(c => c.Owner == owner && c.Provider == provider));

    public Task<IReadOnlyList<PaymentProviderConnection>> GetByOwnerAsync(ConnectionOwner owner, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<PaymentProviderConnection>>(_store.Where(c => c.Owner == owner).ToList());

    public Task AddAsync(PaymentProviderConnection connection, CancellationToken ct) { _store.Add(connection); return Task.CompletedTask; }
    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}

// Mirrors the real resolver's essential contract (refuse when nothing is Connected) rather than always
// succeeding — otherwise the "neither provider connected" test below could never observe the refusal
// GenerateOnlineCheckoutHandler is supposed to preserve.
internal sealed class OnlineCheckoutCredentialResolver : IPaymentProviderCredentialResolver
{
    private readonly OnlineCheckoutConnectionRepository _connections;
    public OnlineCheckoutCredentialResolver(OnlineCheckoutConnectionRepository connections) => _connections = connections;

    public async Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
    {
        var connections = await _connections.GetByOwnerAsync(owner, ct).ConfigureAwait(false);
        if (!connections.Any(c => c.Provider == provider && c.Status == PaymentProviderConnectionStatus.Connected))
            throw new InvalidOperationException("payment.provider_not_connected");
        return new ResolvedProviderCredential("priv-key", IsPlatformFallback: false, PublicKey: "pub-key");
    }
}

internal sealed class OnlineCheckoutSignatureService : ILiqPaySignatureService
{
    public string ComputeSignature(string data, string privateKey) => "sig_" + data;
    public bool VerifySignature(string data, string signature, string privateKey) => true;
    public string EncodeData(object payload) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload)));
}

internal sealed class OnlineCheckoutAlwaysProEntitlement : IProEntitlementQuery
{
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
}

internal sealed class FakeMonobankApiClient : IMonobankApiClient
{
    public Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId, string webHookUrl, string redirectUrl,
        string merchantToken, bool saveCard, string? walletId, CancellationToken cancellationToken)
        => Task.FromResult(("inv-" + orderId, "https://pay.mbnk.biz/" + orderId));

    // #5053 — checkout generation never re-queries a status; INCONCLUSIVE is the honest answer here.
    public Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(
        string invoiceId, string merchantToken, CancellationToken cancellationToken)
        => Task.FromResult<MonobankInvoiceStatusResult?>(null);

    public Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fake covers checkout, not receipts.");

    // #5057 — a checkout fake never refunds; this is the honest answer, not a silent success.
    public Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken cancellationToken)
        => throw new NotSupportedException("This fake covers checkout, not refunds.");
}

// #5047 — GenerateOnlineCheckoutHandler is the fix for "the checkout always requests a LiqPay credential,
// even when only monobank is connected": these tests are written directly against that claim. A payee
// connected only to monobank must get a WORKING monobank checkout, not the `payment.provider_not_connected`
// refusal the bug reported.
public sealed class GenerateOnlineCheckoutHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly ConnectionOwner Payee = ConnectionOwner.Studio(Tenant);
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private const string OrderRef = "booking-001f33db-7a2b-4eb3-a18a-160752aa1971";
    private const string LiqPayCallbackUrl = "https://flowos.app/payments/callback?tenantId=t";
    private const string MonobankWebHookUrl = "https://flowos.app/payments/mono/callback";
    private const string ReturnUrl = "https://flowos.app/s/syntez/book/slot?booked=b";

    private sealed record Harness(
        SeedablePaymentRepository Payments, SeedableOrderRepository Orders, OnlineCheckoutConnectionRepository Connections)
    {
        public GenerateOnlineCheckoutHandler Handler => new(
            Connections,
            new GenerateLiqPayCheckoutHandler(
                Payments, new OrderProvisioner(Orders), new OnlineCheckoutSignatureService(),
                new OnlineCheckoutCredentialResolver(Connections), new OnlineCheckoutAlwaysProEntitlement(),
                NullLogger<GenerateLiqPayCheckoutHandler>.Instance),
            new CreateMonobankInvoiceHandler(
                Payments, new OrderProvisioner(Orders), new FakeMonobankApiClient(),
                new OnlineCheckoutCredentialResolver(Connections), Connections, new OnlineCheckoutAlwaysProEntitlement()));

        public GenerateOnlineCheckoutCommand Command(string orderId = OrderRef, string? clientDisplayName = null, PaymentProvider? provider = null) => new(
            Tenant, Payee, Client, orderId, 10000, "Class",
            LiqPayCallbackUrl, MonobankWebHookUrl, ReturnUrl, ClientDisplayName: clientDisplayName, Provider: provider);
    }

    private static Harness NewHarness() => new(new(), new(), new());

    [Fact]
    public async Task OnlyMonobankConnected_DispatchesToMonobank_NotLiqPay()
    {
        // The reported bug, end to end: before #5047 this always called GenerateLiqPayCheckoutHandler,
        // which throws payment.provider_not_connected for a payee with no LiqPay connection row.
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.Monobank);

        var result = await h.Handler.HandleAsync(h.Command(), CancellationToken.None);

        Assert.Equal(PaymentProvider.Monobank, result.Provider);
        Assert.NotNull(result.MonobankRedirectUrl);
        Assert.Null(result.LiqPayData);
        Assert.Null(result.LiqPaySignature);
    }

    [Fact]
    public async Task OnlyLiqPayConnected_DispatchesToLiqPay()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        var result = await h.Handler.HandleAsync(h.Command(), CancellationToken.None);

        Assert.Equal(PaymentProvider.LiqPay, result.Provider);
        Assert.NotNull(result.LiqPayData);
        Assert.NotNull(result.LiqPaySignature);
        Assert.Null(result.MonobankRedirectUrl);
    }

    [Fact]
    public async Task BothConnected_LiqPayWins()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.Monobank);
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        var result = await h.Handler.HandleAsync(h.Command(), CancellationToken.None);

        Assert.Equal(PaymentProvider.LiqPay, result.Provider);
    }

    // #11046 — the payer chooses between two connected acquirers; the choice reaches the checkout.
    [Theory]
    [InlineData(PaymentProvider.Monobank)]
    [InlineData(PaymentProvider.LiqPay)]
    public async Task BothConnected_TheChosenAcquirerReachesTheCheckout(PaymentProvider chosen)
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.Monobank);
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        var result = await h.Handler.HandleAsync(h.Command(provider: chosen), CancellationToken.None);

        Assert.Equal(chosen, result.Provider);
    }

    [Fact]
    public async Task AChoiceOfAnAcquirerThePayeeDidNotConnect_IsRefused_NotRoutedElsewhere()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Handler.HandleAsync(h.Command(provider: PaymentProvider.Monobank), CancellationToken.None));

        Assert.Equal("payment.provider_not_connected", ex.Message);
    }

    // Review of #11216 — a choice that names an in-person provider is refused even when both online rails are connected: those are never in the online list.
    [Fact]
    public async Task AChoiceOfAnInPersonProvider_IsRefused_EvenWithBothOnlineRailsConnected()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.Monobank);
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Handler.HandleAsync(h.Command(provider: PaymentProvider.PrivatBankTerminal), CancellationToken.None));

        Assert.Equal("payment.provider_not_connected", ex.Message);
    }

    [Fact]
    public async Task ConnectedOnlineProviders_AreListedInOneFixedOrder_AndOnlyTheConnectedOnes()
    {
        var both = NewHarness();
        both.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);
        both.Connections.SeedConnected(Payee, PaymentProvider.Monobank);
        var one = NewHarness();
        one.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        Assert.Equal([PaymentProvider.Monobank, PaymentProvider.LiqPay], await both.Handler.ConnectedOnlineProvidersAsync(Payee, CancellationToken.None));
        Assert.Equal([PaymentProvider.LiqPay], await one.Handler.ConnectedOnlineProvidersAsync(Payee, CancellationToken.None));
        Assert.Empty(await NewHarness().Handler.ConnectedOnlineProvidersAsync(Payee, CancellationToken.None));
    }

    // #5389 — CreateMonobankInvoiceCommand.HandleAsync used to drop ClientDisplayName on the floor: the
    // command carried no such field, so the resulting Payment always rendered as the generic
    // Payments.ClientFallback label ("КЛІЄНТ") in PaymentDetail's hero, indistinguishable from the next
    // client who paid for the same recurring class. Written directly against that claim, the way
    // OnlyMonobankConnected_DispatchesToMonobank_NotLiqPay above is written against #5047's bug report.
    [Fact]
    public async Task OnlyMonobankConnected_ThreadsClientDisplayNameOntoThePayment()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.Monobank);

        await h.Handler.HandleAsync(h.Command(clientDisplayName: "Олена Коваль"), CancellationToken.None);

        var payment = await h.Payments.FindByProviderOrderRefAsync(Tenant, OrderRef, CancellationToken.None);
        Assert.Equal("Олена Коваль", payment?.ClientDisplayName);
    }

    // Same gap existed on the LiqPay branch of this shared command — the two providers must not disagree
    // on whether the paying client's name survives the checkout.
    [Fact]
    public async Task OnlyLiqPayConnected_ThreadsClientDisplayNameOntoThePayment()
    {
        var h = NewHarness();
        h.Connections.SeedConnected(Payee, PaymentProvider.LiqPay);

        await h.Handler.HandleAsync(h.Command(clientDisplayName: "Олена Коваль"), CancellationToken.None);

        var payment = await h.Payments.FindByProviderOrderRefAsync(Tenant, OrderRef, CancellationToken.None);
        Assert.Equal("Олена Коваль", payment?.ClientDisplayName);
    }

    [Fact]
    public async Task NeitherConnected_FallsBackToLiqPaysOwnRefusal()
    {
        // Preserves the pre-#5047 refusal message and shape for the case nothing changed for: no online
        // provider at all. Routing through LiqPay's own credential resolver keeps this one refusal in the
        // one place that already carries its messaging (#3408/#3881/#3668), rather than a second copy here.
        var h = NewHarness();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Handler.HandleAsync(h.Command(), CancellationToken.None));

        Assert.Equal("payment.provider_not_connected", ex.Message);
    }
}
