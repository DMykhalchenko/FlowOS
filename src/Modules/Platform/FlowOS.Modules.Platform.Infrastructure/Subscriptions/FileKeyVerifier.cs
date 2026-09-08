// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Verifies a file-based КЕП (.dat/.jks/.pfx) qualified signature (#5356): an enveloping CAdES-BES CMS/
// PKCS#7 SignedData container carrying both the original document bytes and the signer's certificate —
// System.Security.Cryptography.Pkcs.SignedCms reads this format natively, no external crypto dependency
// needed. PAdES (a signature embedded inside a PDF) is deliberately NOT implemented here: it is a
// different container format needing PDF parsing this repo has no dependency for, tracked as #5367 rather
// than blocking the CAdES half — the same shape of deferral applies to DiiaSignatureVerifier (#5365) for
// its own (external) blocker.
public sealed class FileKeyVerifier : IQualifiedSignatureVerifier
{
    private readonly FileKeyVerifierOptions _options;

    public FileKeyVerifier(IOptions<FileKeyVerifierOptions> options)
    {
        _options = options.Value;
    }

    public SignatureProvider Provider => SignatureProvider.FileKey;

    // Synchronous under the hood — local CPU-bound crypto, no I/O — behind an async seam because the PORT
    // is async (DiiaSignatureVerifier needs a real HTTP round-trip), exactly like IBillingSignatureVerifier's
    // LiqPay adapter is sync work behind an async interface for the same reason.
    public Task<SignatureVerificationOutcome> VerifyAsync(
        byte[] signedArtifact, SigningIdentity expectedSigner, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_options.TrustedCertificatesPem.Count == 0)
            return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_trust_store_not_configured"));

        var cms = new SignedCms();
        X509Certificate2 signerCertificate;
        bool chainBuilt;
        X509ChainStatus[] chainStatus;

        try
        {
            cms.Decode(signedArtifact);
            cms.CheckSignature(verifySignatureOnly: true);

            if (cms.SignerInfos.Count == 0 || cms.SignerInfos[0].Certificate is not { } certificate)
                return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_signer_certificate_missing"));
            signerCertificate = certificate;

            var trustedCertificates = new List<X509Certificate2>(_options.TrustedCertificatesPem.Count);
            try
            {
                using var chain = new X509Chain();
                chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
                // No OCSP/CRL infrastructure behind this feature yet — revocation checking is a follow-up,
                // not silently assumed away: a revoked-but-unchecked certificate is a known gap, tracked
                // rather than hidden behind a comment nobody reads.
                chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;

                foreach (var pem in _options.TrustedCertificatesPem)
                {
                    var trusted = X509Certificate2.CreateFromPem(pem);
                    trustedCertificates.Add(trusted);
                    chain.ChainPolicy.CustomTrustStore.Add(trusted);
                }
                foreach (var cert in cms.Certificates)
                    if (!cert.Equals(signerCertificate))
                        chain.ChainPolicy.ExtraStore.Add(cert);

                chainBuilt = chain.Build(signerCertificate);
                chainStatus = chain.ChainStatus;
            }
            finally
            {
                foreach (var trusted in trustedCertificates)
                    trusted.Dispose();
            }
        }
        catch (CryptographicException ex)
        {
            return Task.FromResult(SignatureVerificationOutcome.Failed($"platform.signing.filekey_signature_invalid:{ex.Message}"));
        }

        if (!chainBuilt)
        {
            var reason = string.Join(", ", chainStatus.Select(s => s.StatusInformation.Trim()));
            return Task.FromResult(SignatureVerificationOutcome.Failed($"platform.signing.filekey_untrusted_chain:{reason}"));
        }

        // A validly chained certificate proves it was issued by an accredited ЦСК — it does not by itself
        // prove it belongs to the person THIS request was addressed to. Correlate on the tax id the signer
        // committed to at request time, when one was captured (SigningIdentity.TaxIdentifier is optional —
        // an AccountHolder ФОП signing under their own name carries none). A substring match against the
        // certificate's Subject DN, where Ukrainian ЦСК practice encodes ІПН/ЄДРПОУ in a SERIALNUMBER
        // field — format-aware parsing per-ЦСК is a follow-up, not required to close this gap safely: a
        // mismatch still fails closed.
        if (!string.IsNullOrWhiteSpace(expectedSigner.TaxIdentifier)
            && !signerCertificate.Subject.Contains(expectedSigner.TaxIdentifier, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_signer_identity_mismatch"));

        // SignedAt is a LEGAL fact — the moment the signer committed to the document, distinct from
        // VerifiedAt (when FlowOS checked it, set by the caller) — and this container is the only source
        // for it. Falling back to DateTimeOffset.UtcNow here used to substitute one fact for the other:
        // "when we happened to verify" silently stood in for "when they signed", with nothing to tell the
        // two apart downstream. A CAdES-BES signer is not required to include signingTime, so failing
        // closed is a real, reachable outcome, not a defensive check against something that can't happen.
        if (GetSigningTime(cms) is not { } signedAt)
            return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_signing_time_missing"));
        var artifactStorageRef = $"filekey/{signerCertificate.Thumbprint}/{Guid.NewGuid():N}";

        return Task.FromResult(SignatureVerificationOutcome.Verified(signerCertificate.Subject, artifactStorageRef, signedAt));
    }

    private static DateTimeOffset? GetSigningTime(SignedCms cms)
    {
        const string SigningTimeOid = "1.2.840.113549.1.9.5";

        foreach (var attribute in cms.SignerInfos[0].SignedAttributes)
        {
            if (attribute.Oid.Value != SigningTimeOid)
                continue;

            foreach (var value in attribute.Values)
                if (value is Pkcs9SigningTime signingTime)
                    return signingTime.SigningTime;
        }

        return null;
    }
}
