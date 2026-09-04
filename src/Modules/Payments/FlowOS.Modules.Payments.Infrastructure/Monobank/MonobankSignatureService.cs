// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankSignatureService : IMonobankSignatureService
{
    private readonly IMonobankPublicKeyCache _keyCache;
    private readonly ILogger<MonobankSignatureService> _logger;

    public MonobankSignatureService(IMonobankPublicKeyCache keyCache, ILogger<MonobankSignatureService> logger)
    {
        _keyCache = keyCache;
        _logger = logger;
    }

    public async Task<bool> VerifySignatureAsync(
        string body, string xSignBase64, string merchantToken, CancellationToken cancellationToken)
    {
        try
        {
            if (await VerifyOnceAsync(body, xSignBase64, merchantToken, cancellationToken).ConfigureAwait(false))
                return true;
        }
        catch (InvalidOperationException ex)
        {
            // An uncached key whose fetch itself failed — monobank down, rate-limiting us, or a
            // credential that no longer works. Same reasoning as the re-fetch catch below: this is not a
            // verdict on THIS signature, and it must not escape as a raw exception that reaches
            // DomainProblemDetailsMiddleware only by accident of its default status mapping (#5092).
            _logger.LogWarning(ex, "monobank public key could not be fetched; treating the callback as unverified.");
            return false;
        }

        // The provider's own instruction for a key that stopped working: "робити запит на отримання
        // нового, коли верифікація підпису з поточним ключем перестане працювати". Without it, one key
        // rotation silently kills every webhook forever — the same shape as the defect this method was
        // fixed for (#5050).
        //
        // The cache decides whether a re-fetch is warranted, and says so; a false means it declined
        // (nothing cached, or the entry is too young to have rotated), and re-verifying against a key
        // that did not change would only burn CPU on what is by then almost certainly a forgery.
        if (!_keyCache.Invalidate(merchantToken))
            return false;

        try
        {
            return await VerifyOnceAsync(body, xSignBase64, merchantToken, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            // The re-fetch itself failed — monobank down, rate-limiting us, or a credential that no
            // longer works. That is not a verdict on THIS signature, and it must not turn an ordinary
            // forged callback into an unhandled 500 on an anonymous endpoint. We already know the
            // signature did not verify against the key we had; answer that.
            _logger.LogWarning(ex, "monobank public key could not be re-fetched; treating the callback as unverified.");
            return false;
        }
    }

    private async Task<bool> VerifyOnceAsync(
        string body, string xSignBase64, string merchantToken, CancellationToken cancellationToken)
    {
        var pem = await _keyCache.GetPublicKeyAsync(merchantToken, cancellationToken).ConfigureAwait(false);

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(pem);

            // X-Sign is a DER-encoded (ASN.1 SEQUENCE) ECDSA signature — monobank's own samples verify it
            // with Go ecdsa.VerifyASN1 and PHP openssl_verify, and its example value begins MEUCIQ...,
            // i.e. 0x30 0x45 0x02 0x21. .NET defaults to IeeeP1363FixedFieldConcatenation, which rejects
            // every DER signature; naming the format is the whole fix (#5050).
            return ecdsa.VerifyData(
                Encoding.UTF8.GetBytes(body),
                Convert.FromBase64String(xSignBase64),
                HashAlgorithmName.SHA256,
                DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException or CryptographicException)
        {
            // A malformed X-Sign is an ordinary refusal; a key we cannot import is OUR misconfiguration
            // wearing the same clothes, and that disguise is exactly why #5050 went unnoticed for months.
            // Log it rather than let a broken key read as a forged callback forever.
            _logger.LogWarning(
                ex, "monobank signature could not be evaluated ({Reason}); treating the callback as unverified.",
                ex.GetType().Name);
            return false;
        }
    }
}
