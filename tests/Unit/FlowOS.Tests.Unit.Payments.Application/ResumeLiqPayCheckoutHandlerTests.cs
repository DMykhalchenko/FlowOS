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

internal sealed class ResumeCredentialResolver : IPaymentProviderCredentialResolver
{
    public string? PublicKey { get; set; } = "pub-key";
    public Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken ct)
        => Task.FromResult(new ResolvedProviderCredential("priv-key", IsPlatformFallback: false, PublicKey: PublicKey));
}

// #4564 — always-Pro: these tests are about resuming an existing checkout, not the entitlement gate,
// which only fires for a brand-new order.
internal sealed class ResumeAlwaysProEntitlement : IProEntitlementQuery
{
    public Task<bool> IsProAsync(TenantId tenant, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsProAsync(PlatformActorId actor, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsAtLeastAsync(TenantId tenant, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
    public Task<bool> IsAtLeastAsync(PlatformActorId actor, ProTier minimumTier, CancellationToken cancellationToken) => Task.FromResult(true);
}

internal sealed class ResumeSignatureService : ILiqPaySignatureService
{
    public string ComputeSignature(string data, string privateKey) => "sig_" + data;
    public bool VerifySignature(string data, string signature, string privateKey) => true;
    public string EncodeData(object payload) => Convert.ToBase64String(
        System.Text.Encoding.UTF8.GetBytes(System.Text.Json.JsonSerializer.Serialize(payload)));
}

// #3637 — a student who reserved a seat, opened the LiqPay checkout and then left the page could never pay
// for that class again. Not a rendering bug: the provider-facing reference is unique per tenant (ADR-0017),
// so `GenerateLiqPayCheckoutHandler` refuses every later checkout under it with `payment.order_id_exists`.
// The seat stayed held and the order stayed owed, on every surface, permanently.
//
// This handler is the way back, and its whole safety argument is one word: it RESUMES. The tests below are
// written against that word — the checkout handed back must be the same charge, not a second one aimed at
// the same debt, or the fix is a double-charge generator (#3414).
public sealed class ResumeLiqPayCheckoutHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly PaymentClientId Client = PaymentClientId.ForCrmClient(Guid.Parse("22222222-2222-2222-2222-222222222222"));
    private const string OrderRef = "booking-001f33db-7a2b-4eb3-a18a-160752aa1971";
    private const string CallbackUrl = "https://flowos.app/payments/callback?tenantId=t";
    private const string ReturnUrl = "https://flowos.app/s/syntez/book/slot?booked=b";

    private sealed record Harness(
        SeedablePaymentRepository Payments,
        SeedableOrderRepository Orders,
        ResumeSignatureService Signature,
        ResumeCredentialResolver Credential)
    {
        public GenerateLiqPayCheckoutHandler Generate =>
            new(Payments, new OrderProvisioner(Orders), Signature, Credential, new ResumeAlwaysProEntitlement(), NullLogger<GenerateLiqPayCheckoutHandler>.Instance);

        public ResumeLiqPayCheckoutHandler Resume =>
            new(Payments, Orders, Signature, Credential);

        public ResumeLiqPayCheckoutQuery Query(string orderRef = OrderRef) =>
            new(Tenant, orderRef, CallbackUrl, ReturnUrl);

        public async Task<int> SettlementCountAsync()
        {
            var order = await Orders.FindBySubjectRefAsync(Tenant, OrderRef, CancellationToken.None);
            return order is null ? 0 : (await Payments.GetByOrderAsync(order.Id, Tenant, CancellationToken.None)).Count;
        }
    }

    private static Harness NewHarness() => new(new SeedablePaymentRepository(), new SeedableOrderRepository(), new(), new());

    private static Task<LiqPayCheckoutResult> AFirstCheckoutAsync(Harness h, long amountKopecks = 10000)
        => h.Generate.HandleAsync(
            new GenerateLiqPayCheckoutCommand(Tenant, ConnectionOwner.Studio(Tenant), Client, OrderRef, amountKopecks, "Class", CallbackUrl, ReturnUrl),
            CancellationToken.None);

    [Fact]
    public async Task ResumesTheExactCheckoutAlreadyIssued_AndWritesNothing()
    {
        // The reported case end to end: the student's first press, then their return to the page.
        var h = NewHarness();
        var first = await AFirstCheckoutAsync(h);
        var settlementsAfterFirst = await h.SettlementCountAsync();

        var resumed = await h.Resume.HandleAsync(h.Query(), CancellationToken.None);

        Assert.NotNull(resumed);
        // Byte-identical, which is the entire safety claim: same order_id, same amount, same action, so
        // LiqPay is being shown the same order rather than a second one against the same booking.
        Assert.Equal(first.Data, resumed.Data);
        Assert.Equal(first.Signature, resumed.Signature);
        // And it is the same ROW — not a fresh attempt that happens to look alike.
        Assert.Equal(first.PaymentId, resumed.PaymentId);
        Assert.Equal(settlementsAfterFirst, await h.SettlementCountAsync());
    }

    [Fact]
    public async Task TheEqualityAboveIsNotVacuous_ADifferentChargeProducesADifferentPayload()
    {
        // The control for the assertion above. FakeSignatureService could in principle return a constant,
        // in which case `Assert.Equal(first.Data, resumed.Data)` would pass for a resume that had silently
        // re-priced the charge. Prove the instrument can say "no" before trusting it when it says "yes".
        var a = NewHarness();
        var b = NewHarness();
        var cheap = await AFirstCheckoutAsync(a, amountKopecks: 10000);
        var dear = await AFirstCheckoutAsync(b, amountKopecks: 25000);

        Assert.NotEqual(cheap.Data, dear.Data);
    }

    // Re-pricing is prevented by the SHAPE of ResumeLiqPayCheckoutQuery, which carries no amount at all —
    // the handler reads it off the attempt because there is nothing else it could read. A test asserting
    // that would have no input to vary and so could never fail; it is stated here instead of faked there.

    [Fact]
    public async Task NoOrderForThisSubject_ReturnsNull()
    {
        var h = NewHarness();
        Assert.Null(await h.Resume.HandleAsync(h.Query("booking-never-existed"), CancellationToken.None));
    }

    [Fact]
    public async Task OrderExistsButNoAttemptUnderThisReference_ReturnsNull()
    {
        // Nothing to resume is not the same as nothing to pay: this is the case the OPEN path covers, and
        // returning null here is what routes the caller to it.
        var h = NewHarness();
        var order = Order.Create(Tenant, ConnectionOwner.Studio(Tenant), Client, OrderRef, 10000, "Class", DateTimeOffset.UtcNow);
        h.Orders.Seed(order);

        Assert.Null(await h.Resume.HandleAsync(h.Query(), CancellationToken.None));
    }

    [Fact]
    public async Task ExpiredAttempt_ReturnsNull_RecoveryGoesThroughGenerateInstead()
    {
        // Deliberate and asserted so it cannot be relaxed by accident: PaymentExpiryWorker flips a 24h-old
        // Pending row to Expired, and RESUMING that exact attempt stays refused, because whether LiqPay still
        // honours a day-old hosted checkout is not knowable from this repository (see the spec's
        // Discrepancies note). #3655 closes the actual gap this used to leave open elsewhere:
        // GenerateLiqPayCheckoutHandler now mints a FRESH attempt with its own provider reference once the
        // most recent one is no longer Pending — see GenerateLiqPayCheckoutHandlerTests — so the booking does
        // not stay unpayable, it is just recovered a different way than resuming this exact row.
        var h = NewHarness();
        await AFirstCheckoutAsync(h);
        var order = await h.Orders.FindBySubjectRefAsync(Tenant, OrderRef, CancellationToken.None);
        var attempt = (await h.Payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None)).Single();
        attempt.Expire(DateTimeOffset.UtcNow);

        Assert.Null(await h.Resume.HandleAsync(h.Query(), CancellationToken.None));
    }

    [Fact]
    public async Task SettledOrder_ReturnsNull_SoResumeCannotBecomeASecondCharge()
    {
        // #3414 wearing the resume hat. The balance refuses, not the row's status — the same question
        // GenerateLiqPayCheckoutHandler asks, in the same words.
        var h = NewHarness();
        var first = await AFirstCheckoutAsync(h);
        var order = await h.Orders.FindBySubjectRefAsync(Tenant, OrderRef, CancellationToken.None);
        var attempt = (await h.Payments.GetByOrderAsync(order!.Id, Tenant, CancellationToken.None)).Single();
        attempt.MarkCompleted("liqpay-txn", DateTimeOffset.UtcNow);

        Assert.Null(await h.Resume.HandleAsync(h.Query(), CancellationToken.None));
        Assert.Equal(first.PaymentId, attempt.Id.Value);
    }

    [Fact]
    public async Task MissingPublicKey_ReturnsNull_RatherThanShippingAPlaceholderLiqPayWouldReject()
    {
        var h = NewHarness();
        await AFirstCheckoutAsync(h);
        h.Credential.PublicKey = null;

        Assert.Null(await h.Resume.HandleAsync(h.Query(), CancellationToken.None));
    }

    // #3881 — a demo tenant's placeholder THROWS here where the empty key above returns null, and the
    // difference is the whole point: a resume that quietly produces nothing renders «спробуйте трохи
    // згодом», a promise this tenant will never keep. The callers map an error code to honest copy; they
    // can map nothing to a null.
    [Fact]
    public async Task PlaceholderCredential_RefusesWithACodeTheUiCanSay_NotSilently()
    {
        var h = NewHarness();
        await AFirstCheckoutAsync(h);
        h.Credential.PublicKey = LiqPayCredential.Placeholder("demo_stand").PublicKey;

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => h.Resume.HandleAsync(h.Query(), CancellationToken.None));

        Assert.Equal("payment.liqpay_demo_credential", ex.Message);
    }
}
