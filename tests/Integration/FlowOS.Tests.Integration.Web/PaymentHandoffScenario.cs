using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Payments.Infrastructure.LiqPay;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Security;
using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #2989 (epic #2986) — the seam nothing guarded: our system hands the payer to a third party and gets
// them back by TWO INDEPENDENT ROUTES.
//
//   · the CALLBACK — server-to-server, signed, authoritative — settles the charge;
//   · the REDIRECT — the payer's own browser, carrying no authority — brings them back whether they
//     paid, abandoned, or pressed back.
//
// These race. #2982 shipped with the return pointing at the class list, so a student who had just paid
// on a third-party site was told nothing at all — and it survived two releases, because no test
// exercises a handoff and no screenshot can show one.
//
// Every assertion here is about RUNTIME BEHAVIOUR of code the diff cannot answer for: does a signed
// callback settle, is Pending distinguishable from failure, does a missing record read as "not paid".
// So all of it is executed against a real database rather than reasoned about.
[Trait("Category", "RequiresContainer")]
public sealed class PaymentHandoffScenario : IClassFixture<ScenarioWorld>
{
    // ONE world per class, not per fact — a container costs seconds and real memory, and xUnit runs
    // classes in parallel. Isolation between facts comes from each using its own TENANT, which is how
    // the real system separates studios (ADR-0002: one database, many tenants).
    private readonly ScenarioWorld _world;

    public PaymentHandoffScenario(ScenarioWorld world) => _world = world;

    private const string PrivateKey = "test_liqpay_private_key";
    private const long PriceKopecks = 30000;

    [Fact]
    public async Task SignedCallback_SettlesThePayment_AgainstItsOrderId()
    {
        var world = _world;
        var tenant = TenantId.New();
        var orderId = "booking-" + Guid.NewGuid();

        await StudentIsHandedToCheckoutAsync(world, tenant, orderId);
        await LiqPayCallsBackAsync(world, tenant, orderId, status: "success");

        var view = await TheReturnPageReadsAsync(world, tenant, orderId);

        Assert.Equal(PaymentStatus.Completed, view.Status);
        // The amount the RECORD carries — what the receipt line must quote, never the slot's price.
        Assert.Equal(PriceKopecks, view.AmountKopecks);
    }

    // The student is home before the callback lands. This is the ORDINARY case, not an edge case: the
    // redirect is a browser hop and the callback is a server round trip, so the race is normal traffic.
    // It must read as "processing", never as failure — telling someone their payment failed when it is
    // merely in flight is the same lie as telling them it succeeded.
    [Fact]
    public async Task StudentReturnsBeforeTheCallbackLands_ThePaymentReadsAsPending_NotAsFailure()
    {
        var world = _world;
        var tenant = TenantId.New();
        var orderId = "booking-" + Guid.NewGuid();

        await StudentIsHandedToCheckoutAsync(world, tenant, orderId);

        var view = await TheReturnPageReadsAsync(world, tenant, orderId);

        Assert.Equal(PaymentStatus.Pending, view.Status);
        Assert.NotEqual(PaymentStatus.Failed, view.Status);
    }

    [Fact]
    public async Task FailedCallback_IsReportedAsFailed_WithItsCode()
    {
        var world = _world;
        var tenant = TenantId.New();
        var orderId = "booking-" + Guid.NewGuid();

        await StudentIsHandedToCheckoutAsync(world, tenant, orderId);
        await LiqPayCallsBackAsync(world, tenant, orderId, status: "failure", failureCode: "card_declined");

        var view = await TheReturnPageReadsAsync(world, tenant, orderId);

        Assert.Equal(PaymentStatus.Failed, view.Status);
        Assert.Equal("card_declined", view.FailureCode);
    }

    // Abandoned at the checkout: no payment row was ever created. This must NOT collapse into Pending —
    // "waiting on your bank" and "nothing was ever charged" are different things to be told, and the
    // second is the case where the student still owes the studio money.
    [Fact]
    public async Task CheckoutAbandoned_ReadsAsNoPayment_NotAsPending()
    {
        var world = _world;
        var tenant = TenantId.New();

        var view = await TheReturnPageReadsAsync(world, tenant, "booking-" + Guid.NewGuid());

        Assert.Null(view.Status);
    }

    // A redelivered webhook must not double-settle. LiqPay retries; a second success on a settled
    // payment is normal traffic, not an attack.
    [Fact]
    public async Task RedeliveredCallback_IsIdempotent()
    {
        var world = _world;
        var tenant = TenantId.New();
        var orderId = "booking-" + Guid.NewGuid();

        await StudentIsHandedToCheckoutAsync(world, tenant, orderId);
        await LiqPayCallsBackAsync(world, tenant, orderId, status: "success");
        await LiqPayCallsBackAsync(world, tenant, orderId, status: "success");

        var view = await TheReturnPageReadsAsync(world, tenant, orderId);

        Assert.Equal(PaymentStatus.Completed, view.Status);
        Assert.Equal(PriceKopecks, view.AmountKopecks);
    }

    // Order ids are per-studio strings, so the same one can legitimately exist in two studios. A return
    // page must never answer about another studio's payment.
    [Fact]
    public async Task AnotherStudiosReturnPage_LearnsNothing_AboutThisPayment()
    {
        var world = _world;
        var tenant = TenantId.New();
        var orderId = "booking-" + Guid.NewGuid();

        await StudentIsHandedToCheckoutAsync(world, tenant, orderId);
        await LiqPayCallsBackAsync(world, tenant, orderId, status: "success");

        var otherStudio = await TheReturnPageReadsAsync(world, TenantId.New(), orderId);

        Assert.Null(otherStudio.Status);
    }

    // ── the handoff's steps ──────────────────────────────────────────────────────────────────────────

    // The spot is already reserved (book-then-pay); this is the payment the checkout creates for it.
    private static async Task StudentIsHandedToCheckoutAsync(ScenarioWorld world, TenantId tenant, string orderId)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        var payment = Payment.Create(tenant, new PaymentClientId(Guid.NewGuid()), orderId, PriceKopecks, "Хатха-йога");

        var repository = new PaymentRepository(db);
        await repository.AddAsync(payment, CancellationToken.None);
        await repository.SaveChangesAsync(CancellationToken.None);
    }

    // The REAL handler and the REAL signature service — a stubbed verifier would prove only that our own
    // stub returns true, which is the shape of test that lets a broken seam ship.
    private static async Task LiqPayCallsBackAsync(
        ScenarioWorld world, TenantId tenant, string orderId, string status, string? failureCode = null)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());

        var data = EncodeCallback(orderId, status);
        var handler = new ProcessLiqPayCallbackHandler(
            new PaymentRepository(db),
            new LiqPaySignatureService(),
            new StaticLiqPayCredential(),
            // The saved-card path (#2296/DEC-067) is a real collaborator of the callback handler, so it
            // is constructed rather than stubbed — this scenario simply never sends card-token fields.
            new SaveStoredPaymentMethodHandler(
                new StoredPaymentMethodRepository(db), new HandoffEncryption(), new Sha256ProviderTokenHasher()));

        await handler.HandleAsync(new ProcessLiqPayCallbackCommand(
            tenant, data, Sign(data), orderId, status, failureCode, null, null, null), CancellationToken.None);
    }

    // Exactly the read BookingPage performs when the student lands back (#2982).
    private static async Task<PaymentStatusView> TheReturnPageReadsAsync(
        ScenarioWorld world, TenantId tenant, string orderId)
    {
        await using var db = new PaymentsDbContext(world.OptionsFor<PaymentsDbContext>());
        return await new GetPaymentStatusByOrderIdQueryHandler(new PaymentRepository(db))
            .HandleAsync(new GetPaymentStatusByOrderIdQuery(tenant, orderId), CancellationToken.None);
    }

    private static string EncodeCallback(string orderId, string status)
        => Convert.ToBase64String(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { order_id = orderId, status })));

    private static string Sign(string data)
    {
        // Workaround: LiqPay v3 mandates SHA1 for signatures — mirrors LiqPaySignatureService.
#pragma warning disable CA5350
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(PrivateKey + data + PrivateKey));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }
}

// The studio's stored LiqPay credential, resolved without a key vault: the subject here is the handoff,
// not key management, and the real signature service still runs against this key.
file sealed class StaticLiqPayCredential : IPaymentProviderCredentialResolver
{
    public Task<ResolvedProviderCredential> ResolveAsync(TenantId tenantId, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(new ResolvedProviderCredential("test_liqpay_private_key", IsPlatformFallback: false));
}

file sealed class HandoffEncryption : ICredentialEncryptionService
{
    public string Encrypt(string plaintext, TenantId tenantId) => $"enc:{plaintext}";
    public string Decrypt(string ciphertext, TenantId tenantId) => ciphertext.Replace("enc:", string.Empty);
}
