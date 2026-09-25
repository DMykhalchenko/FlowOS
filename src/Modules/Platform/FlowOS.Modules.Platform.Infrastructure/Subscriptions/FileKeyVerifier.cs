// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Verifies a file-based КЕП (.dat/.jks/.pfx) qualified signature (#5356): an enveloping CAdES-BES CMS/
// PKCS#7 SignedData container carrying both the original document bytes and the signer's certificate.
// System.Security.Cryptography.Pkcs.SignedCms parses this CONTAINER natively — but the signature
// ALGORITHM is a separate question the file header used to conflate with it (review finding on #5356,
// Zenbook — PR #5369). .NET Core's crypto stack has no extensibility model for new signature algorithms
// (dotnet/runtime#26053/corefx#29461), so it verifies RSA and ECDSA and nothing else; a typical
// accredited-ЦСК КЕП signs with ДСТУ 4145-2002 (the national elliptic-curve standard, hashed with
// ГОСТ 34.311-95 or, in newer profiles, ДСТУ 7564:2014/Купина) — an algorithm this adapter cannot
// verify at all. SupportedPublicKeyAlgorithmOids below checks the signer certificate's OWN algorithm
// against what .NET can actually verify, BEFORE attempting cryptographic verification: the alternative
// — catching whatever CryptographicException an unsupported algorithm throws — cannot tell "this
// signature is forged" apart from "we do not implement this algorithm", and conflating the two is more
// dangerous than either fact alone. Adding ДСТУ 4145 support (Bouncy Castle, which implements it, or an
// external ЦСК crypto provider) changes this adapter's dependency footprint and is the owner's call, not
// bundled into this fix. The same shape of deferral applies to DiiaSignatureVerifier (#5365) for its own
// (external) blocker.
//
// PAdES (#5367): a signature embedded inside a PDF's own byte structure rather than an enveloping CMS
// container. VerifyAsync tells the two apart by magic bytes (IsPdf) and, for a PDF, hands off to
// PAdESSignatureExtractor to pull out the /ByteRange-selected content and the embedded CMS DER — see that
// file's header for why no PDF-parsing library was added for this. From there both shapes converge on the
// exact same SignedCms verification (algorithm allowlist, chain build, tax-id correlation, signing time) —
// a PAdES signature is still "a CMS SignedData, verified the same way", only detached rather than
// enveloping, and only its content selection differs.
public sealed class FileKeyVerifier : IQualifiedSignatureVerifier
{
    // rsaEncryption and id-ecPublicKey — the two public-key algorithm families .NET's crypto stack
    // (CNG on Windows, OpenSSL-backed on Linux) actually implements CMS signature verification for.
    // A certificate whose PublicKey.Oid is neither is on an algorithm SignedCms.CheckSignature cannot
    // verify, ДСТУ 4145-2002 included — see the file header for why that must fail as a distinct,
    // honest outcome rather than as an indistinguishable "invalid signature".
    // internal, not private: FileKeyVerifierTests pins this exact set directly (InternalsVisibleTo) —
    // no ДСТУ 4145 test artifact is constructible with only BCL crypto in this repo's test environment
    // (DSA isn't supported by CertificateRequest at all; ML-DSA is .NET's only other non-RSA/EC signing
    // option and is experimental-only, SYSLIB5006 — not something to depend on in a shipped test), so the
    // regression coverage for "these two and only these two" lives on the allowlist itself.
    internal static readonly HashSet<string> SupportedPublicKeyAlgorithmOids = ["1.2.840.113549.1.1.1", "1.2.840.10045.2.1"];

    private static readonly byte[] PdfMagic = "%PDF-"u8.ToArray();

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
        byte[] signedArtifact, SigningIdentity expectedSigner, string expectedDocumentSha256, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (_options.TrustedCertificatesPem.Count == 0)
            return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_trust_store_not_configured"));

        SignedCms cms;
        byte[] signedContent;
        X509Certificate2 signerCertificate;
        bool chainBuilt;
        X509ChainStatus[] chainStatus;

        try
        {
            if (IsPdf(signedArtifact))
            {
                if (!PAdESSignatureExtractor.TryExtract(signedArtifact, out signedContent, out var cmsDer, out var extractFailure))
                    return Task.FromResult(SignatureVerificationOutcome.Failed(extractFailure!));

                // Detached: the content being signed is the PDF's own ByteRange-selected bytes, not
                // anything embedded in the CMS structure itself — unlike the enveloping CAdES-BES
                // container below, whose ContentInfo carries the signed bytes inline.
                cms = new SignedCms(new ContentInfo(signedContent), detached: true);
                cms.Decode(cmsDer);
            }
            else
            {
                cms = new SignedCms();
                cms.Decode(signedArtifact);
                // Enveloping: after Decode, ContentInfo.Content holds the encapsulated original bytes —
                // the same role signedContent plays for the detached/PAdES branch above.
                signedContent = cms.ContentInfo.Content;
            }

            // #6034 — FileKeyVerifier used to check signature validity, chain and signer correlation
            // with no expected document at all: any validly-signed artefact by a correlated signer
            // passed, regardless of WHAT was signed. Checked against the request's pinned DocumentSha256
            // (set when the document was rendered, #6035) before spending cycles on chain building —
            // a signature over the wrong document is rejected with its own reason key, distinct from an
            // invalid or untrusted signature.
            var actualDocumentSha256 = Convert.ToHexStringLower(SHA256.HashData(signedContent));
            if (!string.Equals(actualDocumentSha256, expectedDocumentSha256, StringComparison.Ordinal))
                return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_document_hash_mismatch"));

            if (cms.SignerInfos.Count == 0 || cms.SignerInfos[0].Certificate is not { } certificate)
                return Task.FromResult(SignatureVerificationOutcome.Failed("platform.signing.filekey_signer_certificate_missing"));
            signerCertificate = certificate;

            // Checked BEFORE CheckSignature, deliberately: an unsupported algorithm (see the file
            // header) throws the SAME CryptographicException a tampered signature would, and catching
            // that generically would report a genuine, valid ДСТУ 4145 КЕП as forged. Decoding the
            // container never needed the algorithm to be implemented — only verifying it does — so the
            // certificate (and its own public-key OID) is available here regardless of which one it is.
            var publicKeyOid = signerCertificate.PublicKey.Oid.Value;
            if (publicKeyOid is null || !SupportedPublicKeyAlgorithmOids.Contains(publicKeyOid))
                return Task.FromResult(SignatureVerificationOutcome.Failed($"platform.signing.filekey_algorithm_not_supported:{publicKeyOid}"));

            cms.CheckSignature(verifySignatureOnly: true);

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
        // certificate's Subject DN, on the assumption that Ukrainian ЦСК practice encodes ІПН/ЄДРПОУ in a
        // SERIALNUMBER field.
        //
        // THAT ASSUMPTION IS UNVERIFIED AGAINST A REAL CERTIFICATE (flagged in review on #5356, Zenbook,
        // PR #5369) — the one real DN this task has seen so far, the official ЦЗО ДСТУ 4145-2002 test
        // example (Fixtures/czo-dstu4145-cades-bes.p7s in FileKeyVerifierTests), carries
        // SERIALNUMBER=1058 — four digits, not an ІПН (10) or ЄДРПОУ (8). One test certificate does not
        // establish real-ЦСК practice either way (it may be a synthetic per-test sequence number rather
        // than the shape a production cert uses), so this is left as-is rather than "fixed" on a guess —
        // but it means the identity check may fail a genuine signer today, and that is a fail-closed
        // (safe) failure mode, not a silent bypass. Needs a real production ЦСК certificate, or
        // authoritative Ukrainian ЦСК DN-profile documentation, to settle which field actually carries
        // the tax id before this can be trusted. Format-aware parsing per-ЦСК is a separate follow-up on
        // top of that.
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
        // #6035 — ISignedArtifactStore no longer appends an extension; a reference carries its own.
        var artifactStorageRef = $"filekey/{signerCertificate.Thumbprint}/{Guid.NewGuid():N}.p7s";

        return Task.FromResult(SignatureVerificationOutcome.Verified(signerCertificate.Subject, artifactStorageRef, signedAt));
    }

    private static bool IsPdf(byte[] data) => data.Length >= PdfMagic.Length && data.AsSpan(0, PdfMagic.Length).SequenceEqual(PdfMagic);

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
