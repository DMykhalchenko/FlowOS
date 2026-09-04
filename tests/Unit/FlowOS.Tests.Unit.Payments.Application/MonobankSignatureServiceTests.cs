using System.Text;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Infrastructure.Monobank;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #5050 — driven by monobank's OWN published webhook-verification vector (the example pubkey, X-Sign and
// body bytes printed beside the Go/PHP/Node samples in api.monobank.ua/docs/acquiring.html), because a
// signature test that mints its own key pair proves only that .NET agrees with itself. Both defects this
// suite pins were invisible to exactly that kind of test:
//
//   1. GET /api/merchant/pubkey returns the key BASE64-ENCODED; passing it to ImportFromPem throws.
//   2. X-Sign is DER (ASN.1 SEQUENCE); .NET's VerifyData defaults to IEEE P1363 and rejects it.
//
// There was no test of this class at all before, and every other suite stubs IMonobankSignatureService to
// return true — so the rail was dead and green at the same time.
public sealed class MonobankSignatureServiceTests
{
    // Exactly as the API returns it: base64 of a PEM block.
    private const string PubKeyAsTheApiReturnsIt =
        "LS0tLS1CRUdJTiBQVUJMSUMgS0VZLS0tLS0KTUZrd0V3WUhLb1pJemowQ0FRWUlLb1pJemowREFRY0RRZ0FFQUc1LzZ3NnZubGJZb0ZmRHlYWE4vS29CbVVjTgo3NWJSUWg4MFBhaEdldnJoanFCQnI3OXNSS0JSbnpHODFUZVQ5OEFOakU1c0R3RmZ5Znhub0ZJcmZBPT0KLS0tLS1FTkQgUFVCTElDIEtFWS0tLS0tCg==";

    private const string XSign =
        "MEUCIQC/mVKhi8FKoayul2Mim3E2oaIOCNJk5dEXxTqbkeJSOQIgOM0hsW0qcP2H8iXy1aQYpmY0SJWEaWur7nQXlKDCFxA=";

    // Byte-for-byte the body the vector was signed over — any reformatting invalidates the signature,
    // which is the point of pinning a real one.
    private const string Body = """
        {
          "invoiceId": "p2_9ZgpZVsl3",
          "status": "created",
          "failureReason": "string",
          "amount": 4200,
          "ccy": 980,
          "finalAmount": 4200,
          "createdDate": "2019-08-24T14:15:22Z",
          "modifiedDate": "2019-08-24T14:15:22Z",
          "reference": "84d0070ee4e44667b31371d8f8813947",
          "cancelList": [
            {
              "status": "processing",
              "amount": 4200,
              "ccy": 980,
              "createdDate": "2019-08-24T14:15:22Z",
              "modifiedDate": "2019-08-24T14:15:22Z",
              "approvalCode": "662476",
              "rrn": "060189181768",
              "extRef": "635ace02599849e981b2cd7a65f417fe"
            }
          ]
        }
        """;

    [Fact]
    public async Task VerifiesTheProvidersOwnPublishedVector()
    {
        var (service, cache) = Service();

        Assert.True(await service.VerifySignatureAsync(Body, XSign, "tok", CancellationToken.None));
        Assert.Equal(1, cache.Fetches); // the happy path costs exactly one key fetch
    }

    // The control the assertion above is worthless without: if a tampered body ALSO verified, the method
    // would be answering "true" rather than answering the question.
    [Fact]
    public async Task RejectsTheSameVectorWithOneBodyByteChanged()
    {
        var (service, _) = Service();
        var tampered = Body.Replace("\"amount\": 4200", "\"amount\": 4201", StringComparison.Ordinal);

        Assert.False(await service.VerifySignatureAsync(tampered, XSign, "tok", CancellationToken.None));
    }

    [Fact]
    public async Task RejectsAGarbageSignature_WithoutThrowing()
    {
        var (service, _) = Service();

        Assert.False(await service.VerifySignatureAsync(Body, "not-base64-at-all", "tok", CancellationToken.None));
    }

    // The provider's documented instruction for a key that stopped verifying: fetch a new one. Without
    // this, one rotation kills every webhook permanently and silently.
    [Fact]
    public async Task OnFailure_RefetchesTheKeyOnce_SoARotationRecovers()
    {
        var cache = new FakeKeyCache(StaleKeyPem, ThenTheRealKey);
        var service = new MonobankSignatureService(cache, NullLogger<MonobankSignatureService>.Instance);

        Assert.True(await service.VerifySignatureAsync(Body, XSign, "tok", CancellationToken.None));
        Assert.Equal(2, cache.Fetches);
        Assert.Equal(1, cache.Invalidations);
    }

    // ...but only when the cache says a re-fetch is worth making. /payments/mono/callback is anonymous,
    // so a forged signature that could evict the key would also force an outbound request to monobank —
    // an amplifier that ends with monobank rate-limiting us and the merchant's REAL callbacks failing.
    // When the cache declines, the verifier stops rather than re-checking a key it knows did not change.
    [Fact]
    public async Task WhenTheCacheDeclinesToRefetch_NoSecondFetchIsMade()
    {
        var cache = new FakeKeyCache(RealKeyPem) { InvalidateRefused = true };
        var service = new MonobankSignatureService(cache, NullLogger<MonobankSignatureService>.Instance);

        Assert.False(await service.VerifySignatureAsync(Body, "MEUCIQCAAAAA", "tok", CancellationToken.None));
        Assert.Equal(1, cache.Fetches);
        Assert.Equal(1, cache.Invalidations); // it asked; the cache said no
    }

    // A re-fetch that fails — monobank down, or rate-limiting us — is not a verdict on this signature.
    // It must answer "unverified" rather than escape as an exception, which on this anonymous endpoint
    // would be a 500 that any caller could trigger at will.
    [Fact]
    public async Task WhenTheRefetchItselfFails_TheCallbackIsUnverified_NotAnException()
    {
        var cache = new ThrowingOnRefetchCache(RealKeyPem);
        var service = new MonobankSignatureService(cache, NullLogger<MonobankSignatureService>.Instance);

        Assert.False(await service.VerifySignatureAsync(Body, "MEUCIQCAAAAA", "tok", CancellationToken.None));
    }

    // The uncached-fetch twin of the test above (#5092): when a merchant key was never cached, the
    // FIRST call into VerifyOnceAsync is the one that fails — it must answer "unverified" the same way,
    // not escape uncaught. It used to: only the re-fetch call was wrapped in a try/catch.
    [Fact]
    public async Task WhenTheFirstUncachedFetchFails_TheCallbackIsUnverified_NotAnException()
    {
        var cache = new ThrowingKeyCache();
        var service = new MonobankSignatureService(cache, NullLogger<MonobankSignatureService>.Instance);

        Assert.False(await service.VerifySignatureAsync(Body, XSign, "tok", CancellationToken.None));
    }

    // Never serves a key — models a merchant token whose stored credential is no longer valid, throwing
    // the way the real cache does when the pubkey fetch fails.
    private sealed class ThrowingKeyCache : IMonobankPublicKeyCache
    {
        public Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken)
            => Task.FromException<string>(new InvalidOperationException("payment.monobank_not_configured"));

        public bool Invalidate(string merchantToken) => false;
    }

    // Serves a key once, then throws the way the real cache does when the pubkey fetch fails.
    private sealed class ThrowingOnRefetchCache(string pem) : IMonobankPublicKeyCache
    {
        private bool _invalidated;

        public Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken)
            => _invalidated
                ? Task.FromException<string>(new InvalidOperationException("payment.monobank_not_configured"))
                : Task.FromResult(pem);

        public bool Invalidate(string merchantToken)
        {
            _invalidated = true;
            return true;
        }
    }

    private static (MonobankSignatureService Service, FakeKeyCache Cache) Service()
    {
        var cache = new FakeKeyCache(RealKeyPem);
        return (new MonobankSignatureService(cache, NullLogger<MonobankSignatureService>.Instance), cache);
    }

    private static string RealKeyPem => Encoding.UTF8.GetString(Convert.FromBase64String(PubKeyAsTheApiReturnsIt));

    // A syntactically valid, wrong key — stands in for the key monobank rotated away from.
    private static string StaleKeyPem => Encoding.UTF8.GetString(Convert.FromBase64String(
        "LS0tLS1CRUdJTiBQVUJMSUMgS0VZLS0tLS0KTUZrd0V3WUhLb1pJemowQ0FRWUlLb1pJemowREFRY0RRZ0FFK0UxRnBVZzczYmhGdmp2SzlrMlhJeTZtQkU1MQpib2F0RU1qU053Z1l5ZW55blpZQWh3Z3dyTGhNY0FpT25SYzNXWGNyMGRrY2NvVnFXcVBhWVQ5T3hRPT0KLS0tLS1FTkQgUFVCTElDIEtFWS0tLS0tCg=="));

    private static string ThenTheRealKey => Encoding.UTF8.GetString(Convert.FromBase64String(PubKeyAsTheApiReturnsIt));

    // Returns each supplied key in turn, then repeats the last — so a test can model a rotation without
    // any HTTP. Counts fetches and invalidations, because "did it re-fetch" is the actual claim.
    private sealed class FakeKeyCache : IMonobankPublicKeyCache
    {
        private readonly string[] _keys;
        private int _index;

        public FakeKeyCache(params string[] keys) => _keys = keys;

        public int Fetches { get; private set; }

        public int Invalidations { get; private set; }

        public Task<string> GetPublicKeyAsync(string merchantToken, CancellationToken cancellationToken)
        {
            Fetches++;
            var key = _keys[Math.Min(_index, _keys.Length - 1)];
            return Task.FromResult(key);
        }

        // Models the real cache's contract: it reports whether it actually dropped an entry. Set
        // InvalidateRefused to model the cooldown declining a re-fetch.
        public bool InvalidateRefused { get; set; }

        public bool Invalidate(string merchantToken)
        {
            Invalidations++;
            if (InvalidateRefused)
                return false;

            _index++;
            return true;
        }
    }
}
