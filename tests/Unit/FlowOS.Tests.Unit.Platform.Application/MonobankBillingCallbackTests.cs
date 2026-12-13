using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Billing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

/// <summary>
/// #5162 — the incoming half of the Monobank acquirer: whether a callback is authentic, and what it says.
/// </summary>
/// <remarks>
/// The refusals are the point. A verifier that cannot say no is not a verifier, and on this path a "yes"
/// applies money to a subscription: the callback is the AUTHORITATIVE result, arriving unauthenticated on a
/// public endpoint, so the signature is the only thing standing between a forged POST and an activated Pro
/// subscription nobody paid for.
/// </remarks>
public sealed class MonobankBillingCallbackTests
{
    private const string Body = """{"invoiceId":"i-1","status":"success","reference":"plat:capture:studio:0e4c5a1b2d3f4a5b6c7d8e9f0a1b2c3d:n1"}""";

    // --- signature verification ---

    [Fact]
    public async Task AGenuineSignature_Verifies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = Verifier(key, out _);

        Assert.True(await verifier.VerifyAsync(Body, Sign(key, Body), CancellationToken.None));
    }

    // An UNSIGNED callback — the shape a forger posts first, because it costs nothing.
    [Theory]
    [InlineData("")]
    [InlineData("not-base64!")]
    public async Task AnUnsignedOrMalformedSignature_IsRefused(string signature)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = Verifier(key, out _);

        Assert.False(await verifier.VerifyAsync(Body, signature, CancellationToken.None));
    }

    // Signed correctly, by SOMEONE ELSE. This is the control that makes the first test mean "we checked the
    // key" rather than "we checked that the bytes parse".
    [Fact]
    public async Task ASignatureFromAnotherKey_IsRefused()
    {
        using var ours = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var theirs = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = Verifier(ours, out _);

        Assert.False(await verifier.VerifyAsync(Body, Sign(theirs, Body), CancellationToken.None));
    }

    // A genuine signature over a DIFFERENT body — the tamper case: an attacker replaying a real callback
    // with the amount or the reference edited.
    [Fact]
    public async Task ASignatureOverADifferentBody_IsRefused()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var verifier = Verifier(key, out _);
        var tampered = Body.Replace("success", "success ");

        Assert.False(await verifier.VerifyAsync(tampered, Sign(key, Body), CancellationToken.None));
    }

    // The provider rotates its key and instructs callers to re-request on failure. Without the re-fetch one
    // rotation silently kills every webhook forever — and it looks exactly like a run of forgeries.
    [Fact]
    public async Task AFailedVerification_RefetchesTheKeyOnce_AndSucceedsAfterARotation()
    {
        using var oldKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var newKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new RotatingKeyCache(oldKey);
        var verifier = new MonobankBillingSignatureVerifier(keys, NullLogger<MonobankBillingSignatureVerifier>.Instance);

        keys.RotateTo(newKey);
        Assert.True(await verifier.VerifyAsync(Body, Sign(newKey, Body), CancellationToken.None));
        Assert.Equal(1, keys.Invalidations);
    }

    // ...and exactly ONCE. A cache that declines the re-fetch (nothing stored, or an entry too young to
    // have rotated) must end the attempt, or every forged callback becomes a free outbound request against
    // the acquirer's API and our own request path.
    [Fact]
    public async Task WhenTheCacheDeclinesARefetch_TheCallbackIsRefused_WithNoSecondAttempt()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var forger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var keys = new RotatingKeyCache(key) { AllowInvalidate = false };
        var verifier = new MonobankBillingSignatureVerifier(keys, NullLogger<MonobankBillingSignatureVerifier>.Instance);

        Assert.False(await verifier.VerifyAsync(Body, Sign(forger, Body), CancellationToken.None));
        Assert.Equal(1, keys.Fetches);
    }

    // The acquirer being unreachable is not a verdict on this signature — but "unverified" is still the only
    // safe answer, and it must not escape as an unhandled exception on an anonymous public endpoint.
    [Fact]
    public async Task WhenTheKeyCannotBeFetched_TheCallbackIsUnverified_NotAnUnhandledError()
    {
        var verifier = new MonobankBillingSignatureVerifier(
            new UnreachableKeyCache(), NullLogger<MonobankBillingSignatureVerifier>.Instance);

        Assert.False(await verifier.VerifyAsync(Body, "MEUCIQ==", CancellationToken.None));
    }

    // --- callback translation ---

    [Theory]
    [InlineData("success", BillingChargeOutcome.Success)]
    [InlineData("failure", BillingChargeOutcome.Failure)]
    [InlineData("reversed", BillingChargeOutcome.Refunded)]
    [InlineData("expired", BillingChargeOutcome.Failure)]
    [InlineData("created", BillingChargeOutcome.Pending)]
    [InlineData("processing", BillingChargeOutcome.Pending)]
    [InlineData("hold", BillingChargeOutcome.Pending)]
    [InlineData("something-monobank-added-later", BillingChargeOutcome.Pending)]
    public void Translate_ClassifiesMonobanksOwnStatusVocabulary(string status, BillingChargeOutcome expected)
    {
        var result = new MonobankBillingCallbackTranslator().Translate($$"""{"status":"{{status}}","reference":"o-1"}""");

        Assert.Equal(expected, result.Outcome);
        // The acquirer's own word is carried, not replaced by the outcome: two distinct words that both
        // classify as Failure must still dedup separately.
        Assert.Equal(status, result.StatusKey);
    }

    // OUR merchant reference, never Monobank's invoiceId — the reconcile core correlates on the order id it
    // minted, and an invoice id means nothing to it.
    [Fact]
    public void Translate_ReadsOurOwnReference_NotTheAcquirersInvoiceId()
    {
        var result = new MonobankBillingCallbackTranslator().Translate(Body);

        Assert.Equal("plat:capture:studio:0e4c5a1b2d3f4a5b6c7d8e9f0a1b2c3d:n1", result.OrderId);
        Assert.True(BillingOrderReference.TryParse(result.OrderId, out _));
    }

    // Monobank discloses the last FOUR digits, where LiqPay's mask2 discloses two. The core stores what it
    // is given precisely so one acquirer's shortening rule cannot truncate the other's tail.
    [Fact]
    public void Translate_TakesTheCardTokenAndTheFourDigitsMonobankDiscloses()
    {
        const string payload = """
            {"status":"success","reference":"o-1",
             "walletData":{"cardToken":"tok-abc","walletId":"studio-1"},
             "paymentInfo":{"maskedPan":"444444******4321","paymentSystem":"visa"}}
            """;

        var result = new MonobankBillingCallbackTranslator().Translate(payload);

        Assert.Equal("tok-abc", result.CardToken);
        Assert.Equal("4321", result.CardLast);
        Assert.Equal("visa", result.CardBrand);
    }

    // Staging walk of #11972 (02.12): a test-mode maskedPan disclosed fewer than four trailing digits, and the fixed four-character
    // cut stored «**42», drawn as «•• **42». The tail is the digits after the last mask character, at most four.
    [Theory]
    [InlineData("444444******4321", "4321")]
    [InlineData("424242******42", "42")]
    [InlineData("4242424242**42", "42")]
    [InlineData("******", null)]
    public void Translate_TakesOnlyTheTrailingDigits_AsTheCardTail(string maskedPan, string? expected)
    {
        var payload = $$$"""{"status":"success","reference":"o-1","paymentInfo":{"maskedPan":"{{{maskedPan}}}","paymentSystem":"visa"}}""";

        Assert.Equal(expected, new MonobankBillingCallbackTranslator().Translate(payload).CardLast);
    }

    // A capture callback that carries no card data at all (a failure, say) must translate rather than throw
    // — the reconcile core needs the failure, and there is no card to report.
    [Fact]
    public void Translate_WithNoCardData_ReportsNoCard_RatherThanThrowing()
    {
        var result = new MonobankBillingCallbackTranslator().Translate("""{"status":"failure","reference":"o-1"}""");

        Assert.Null(result.CardToken);
        Assert.Null(result.CardLast);
        Assert.Null(result.CardBrand);
    }

    // --- helpers ---

    // #12828 — the charge's amount, and what went back: the accepted entries of cancelList only.
    [Theory]
    [InlineData("""{"status":"success","reference":"o-1","amount":50000}""", 50000L, null)]
    [InlineData("""{"status":"reversed","reference":"o-1","amount":50000}""", 50000L, null)]
    [InlineData("""{"status":"reversed","reference":"o-1","amount":50000,"cancelList":[{"status":"success","amount":10000},{"status":"failure","amount":40000},{"status":"success","amount":5000}]}""", 50000L, 15000L)]
    [InlineData("""{"status":"success","reference":"o-1","cancelList":[{"status":"processing","amount":100}]}""", null, null)]
    public void Translate_ReadsTheChargedAndTheReturnedKopecks(string payload, long? amount, long? refunded)
    {
        var result = new MonobankBillingCallbackTranslator().Translate(payload);

        Assert.Equal(amount, result.AmountKopecks);
        Assert.Equal(refunded, result.RefundedKopecks);
    }

    private static MonobankBillingSignatureVerifier Verifier(ECDsa key, out RotatingKeyCache cache)
    {
        cache = new RotatingKeyCache(key);
        return new MonobankBillingSignatureVerifier(cache, NullLogger<MonobankBillingSignatureVerifier>.Instance);
    }

    // DER (ASN.1 SEQUENCE), which is what Monobank sends and what .NET does NOT default to — signing the
    // fixture the same way keeps this test honest about the format the production code must name.
    private static string Sign(ECDsa key, string body)
        => Convert.ToBase64String(key.SignData(
            Encoding.UTF8.GetBytes(body), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

    private sealed class RotatingKeyCache : IMonobankBillingPublicKeyCache
    {
        private ECDsa _current;
        private ECDsa? _next;

        public RotatingKeyCache(ECDsa current) => _current = current;

        public bool AllowInvalidate { get; init; } = true;
        public int Fetches { get; private set; }
        public int Invalidations { get; private set; }

        public void RotateTo(ECDsa next) => _next = next;

        public Task<string> GetPublicKeyAsync(CancellationToken cancellationToken)
        {
            Fetches++;
            return Task.FromResult(_current.ExportSubjectPublicKeyInfoPem());
        }

        public bool Invalidate()
        {
            Invalidations++;
            if (!AllowInvalidate)
                return false;

            if (_next is not null)
                _current = _next;

            return true;
        }

        public void Dispose()
        {
        }
    }

    private sealed class UnreachableKeyCache : IMonobankBillingPublicKeyCache
    {
        public Task<string> GetPublicKeyAsync(CancellationToken cancellationToken)
            => throw new InvalidOperationException("platform.billing.public_key_unavailable");

        public bool Invalidate() => false;

        public void Dispose()
        {
        }
    }
}
