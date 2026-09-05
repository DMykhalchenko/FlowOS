// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// Verifies a platform-billing webhook posted by Monobank (#5162): an ECDSA signature over the RAW BODY,
// checked with the ACQUIRER'S public key, which is fetched over HTTP and rotates.
//
// That is a different shape from LiqPay's, and it is the reason IBillingSignatureVerifier is async: LiqPay
// verifies with a shared secret already bound in options — a pure computation with no I/O — so the seam was
// synchronous, and a synchronous seam leaves only blocking on the key fetch inside a request path, trading
// a rejected forgery for a starved thread pool.
public sealed class MonobankBillingSignatureVerifier : IBillingSignatureVerifier
{
    private readonly IMonobankBillingPublicKeyCache _keys;
    private readonly ILogger<MonobankBillingSignatureVerifier> _logger;

    internal MonobankBillingSignatureVerifier(
        IMonobankBillingPublicKeyCache keys, ILogger<MonobankBillingSignatureVerifier> logger)
    {
        _keys = keys;
        _logger = logger;
    }

    // `data` is the callback's raw body exactly as posted, `signature` its X-Sign header — the two things
    // the endpoint hands every acquirer's verifier, whatever each calls them.
    public async Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
    {
        if (await VerifyOnceAsync(data, signature, cancellationToken).ConfigureAwait(false))
            return true;

        // The provider's own instruction for a key that stopped working. The cache decides whether a
        // re-fetch is warranted and says so; false means it declined, and re-verifying against a key that
        // did not change would only burn CPU on what is by then almost certainly a forgery.
        if (!_keys.Invalidate())
            return false;

        return await VerifyOnceAsync(data, signature, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> VerifyOnceAsync(string data, string signature, CancellationToken cancellationToken)
    {
        string pem;
        try
        {
            pem = await _keys.GetPublicKeyAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or HttpRequestException
                                       or FormatException
                                       or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            // The key could not be fetched — the acquirer is down, rate-limiting us, or the credential no
            // longer works. That is not a verdict on THIS signature, but the only safe answer is still
            // "unverified": the caller must not apply a callback we could not check. Logged so an outage
            // does not read as a run of forgeries. A genuine shutdown cancellation propagates.
            _logger.LogWarning(ex, "monobank public key could not be fetched; treating the callback as unverified.");
            return false;
        }

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pem);

            // X-Sign is a DER-encoded (ASN.1 SEQUENCE) ECDSA signature. .NET defaults to
            // IeeeP1363FixedFieldConcatenation, which rejects every DER signature — naming the format is
            // the whole difference between "verifies" and "silently refuses every real callback", and it
            // cost the Payments module months before #5050 found it. Repeated here deliberately: the two
            // modules cannot share code across a boundary, so they must at least share the lesson.
            return ecdsa.VerifyData(
                Encoding.UTF8.GetBytes(data),
                Convert.FromBase64String(signature),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or CryptographicException)
        {
            // A malformed X-Sign is an ordinary refusal; a key we cannot import is OUR misconfiguration
            // wearing the same clothes. Log it, so a broken key does not read as a forged callback forever.
            _logger.LogWarning(
                ex, "monobank signature could not be evaluated ({Reason}); treating the callback as unverified.",
                ex.GetType().Name);
            return false;
        }
    }
}
