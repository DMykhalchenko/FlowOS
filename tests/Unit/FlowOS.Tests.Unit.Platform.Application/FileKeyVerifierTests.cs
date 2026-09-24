// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #5356 — the acceptance criterion calls for "an integration test against a real or fixture CAdES/PAdES
// signed artifact and a known qualified-CA chain". Most of this suite builds its own fixture: a
// self-signed root (standing in for an accredited ЦСК) issues a leaf certificate, which signs the
// artifact into a REAL CAdES-BES (CMS/PKCS#7 SignedData) container — the exact format FileKeyVerifier
// reads. The signature, the chain build, and the tax-id correlation are all exercised for real; only the
// root's real-world accreditation is out of reach in a test. One test (below, using
// Fixtures/czo-dstu4145-cades-bes.p7s) uses an ACTUAL official ЦЗО example instead, for the one case a
// self-built RSA/EC fixture cannot reach at all: a real ДСТУ 4145-2002 signature.
public sealed class FileKeyVerifierTests : IDisposable
{
    private const string TaxId = "1234567890";
    private static readonly byte[] Document = "Акт приймання-передачі №1"u8.ToArray();
    private static readonly string DocumentSha256 = Convert.ToHexStringLower(SHA256.HashData(Document));
    private static readonly string OtherDocumentSha256 = Convert.ToHexStringLower(SHA256.HashData("Зовсім інший документ"u8.ToArray()));

    private readonly X509Certificate2 _root;
    private readonly X509Certificate2 _leaf;

    public FileKeyVerifierTests()
    {
        (_root, _leaf) = BuildCertificateChain();
    }

    public void Dispose()
    {
        _leaf.Dispose();
        _root.Dispose();
    }

    [Fact]
    public async Task VerifyAsync_AValidCadesSignatureChainedToATrustedCa_ReturnsVerified()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.True(outcome.IsVerified);
        Assert.Equal(_leaf.Subject, outcome.CertificateSubject);
        Assert.False(string.IsNullOrWhiteSpace(outcome.ArtifactStorageRef));
        Assert.NotNull(outcome.SignedAt);
    }

    [Fact]
    public async Task VerifyAsync_ASignatureNotChainedToAnyConfiguredCa_Fails()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        using var otherRoot = BuildRoot("CN=Other Root ЦСК");
        var verifier = BuildVerifier(otherRoot);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Contains("untrusted_chain", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_ATamperedArtifact_FailsSignatureCheck()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        artifact[^1] ^= 0xFF; // corrupt the trailing byte of the encoded CMS container
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
    }

    [Fact]
    public async Task VerifyAsync_ATaxIdentifierNotMatchingTheCertificate_Fails()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Хтось Інший", SignerRole.AccountHolder, "0000000000");

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_signer_identity_mismatch", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_NoTrustedCertificatesConfigured_Fails()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = new FileKeyVerifier(Options.Create(new FileKeyVerifierOptions()));
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_trust_store_not_configured", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_ASignatureOverADifferentDocumentThanThePinnedHash_FailsAsDocumentHashMismatch()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, OtherDocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_document_hash_mismatch", outcome.FailureReason);
    }

    // Pins the exact allowlist FileKeyVerifier.VerifyAsync checks BEFORE ever calling CheckSignature — so
    // a certificate on an unsupported algorithm fails as "algorithm not supported", never as "signature
    // invalid" (the two used to be indistinguishable — review finding on #5356, Zenbook, PR #5369). See
    // the next test for the real-world case this allowlist exists for.
    [Fact]
    public void SupportedPublicKeyAlgorithmOids_IsExactlyRsaAndEc()
    {
        Assert.Equal(2, FileKeyVerifier.SupportedPublicKeyAlgorithmOids.Count);
        Assert.Contains("1.2.840.113549.1.1.1", FileKeyVerifier.SupportedPublicKeyAlgorithmOids); // rsaEncryption
        Assert.Contains("1.2.840.10045.2.1", FileKeyVerifier.SupportedPublicKeyAlgorithmOids); // id-ecPublicKey
    }

    // The real-world case pinned above: a typical accredited-ЦСК КЕП signs with ДСТУ 4145-2002, which
    // .NET's crypto stack cannot verify at all (no extensibility model for new signature algorithms —
    // dotnet/runtime#26053). Reproduced against the OFFICIAL ЦЗО example (Fixtures/czo-dstu4145-cades-bes.p7s
    // — see the file header) rather than a self-built artifact: DSA isn't supported by CertificateRequest
    // at all (measured — no such constructor exists), and ML-DSA, .NET's only other non-RSA/EC signing
    // option, is experimental-only (SYSLIB5006). Before the fix, this exact artifact was reported as
    // `filekey_signature_invalid` — a genuine, valid КЕП read as forged (measured independently by
    // Zenbook against czo.gov.ua, then reproduced here). The expected OID is read from the fixture
    // itself, not hardcoded, so this test can't drift from what the artifact actually carries.
    [Fact]
    public async Task VerifyAsync_ARealDstu4145CadesArtifactFromCzo_FailsAsAlgorithmNotSupported_NeverAsInvalidSignature()
    {
        var artifact = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "czo-dstu4145-cades-bes.p7s"));

        var cms = new SignedCms();
        cms.Decode(artifact);
        var expectedOid = cms.SignerInfos[0].Certificate!.PublicKey.Oid.Value;
        // The fixture's own encapsulated content, hashed — so the pinned-hash check (#6034) passes and
        // this test still exercises only what it's named for: the algorithm gate, not document identity.
        var fixtureDocumentSha256 = Convert.ToHexStringLower(SHA256.HashData(cms.ContentInfo.Content));

        var verifier = BuildVerifier(_root); // trust store is irrelevant here — the gate fires before chain building
        var signer = new SigningIdentity("Тест Тестович", SignerRole.AccountHolder, null);

        var outcome = await verifier.VerifyAsync(artifact, signer, fixtureDocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal($"platform.signing.filekey_algorithm_not_supported:{expectedOid}", outcome.FailureReason);
        Assert.NotEqual("1.2.840.113549.1.1.1", expectedOid); // sanity: the fixture is not quietly RSA
    }

    // SignedAt is a legal fact (the moment the signer committed), distinct from VerifiedAt (when FlowOS
    // checked it) — a CAdES-BES signer is not required to carry the optional signingTime attribute, and
    // this container is the only source for that fact. Verification used to substitute
    // DateTimeOffset.UtcNow here, silently recording "when we verified" as "when they signed". Pinned
    // fail-closed per review on #5356 (Zenbook, PR #5369).
    [Fact]
    public async Task VerifyAsync_ACadesSignatureWithNoSigningTimeAttribute_FailsRatherThanSubstitutingVerificationTime()
    {
        var artifact = SignEnvelopingCmsWithoutSigningTime(Document, _leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, DocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_signing_time_missing", outcome.FailureReason);
        Assert.Null(outcome.SignedAt);
    }

    // #5367 — the PAdES half: FileKeyVerifier detects "%PDF-" and routes through PAdESSignatureExtractor
    // instead of decoding the artifact as an enveloping CMS container. BuildPAdESPdf constructs a real,
    // byte-accurate signed PDF fixture (real ByteRange numbers, a real detached CMS signature computed
    // over exactly the bytes they select) — mirroring how SignEnvelopingCms builds a real CAdES fixture
    // above, just for the other container shape.
    [Fact]
    public async Task VerifyAsync_AValidPAdESSignatureChainedToATrustedCa_ReturnsVerified()
    {
        var artifact = BuildPAdESPdf(_leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, ExpectedPAdESDocumentSha256(artifact), CancellationToken.None);

        Assert.True(outcome.IsVerified);
        Assert.Equal(_leaf.Subject, outcome.CertificateSubject);
        Assert.False(string.IsNullOrWhiteSpace(outcome.ArtifactStorageRef));
        Assert.NotNull(outcome.SignedAt);
    }

    [Fact]
    public async Task VerifyAsync_APAdESSignatureNotChainedToAnyConfiguredCa_Fails()
    {
        var artifact = BuildPAdESPdf(_leaf);
        using var otherRoot = BuildRoot("CN=Other Root ЦСК PAdES");
        var verifier = BuildVerifier(otherRoot);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, ExpectedPAdESDocumentSha256(artifact), CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Contains("untrusted_chain", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_APAdESArtifactWithATamperedByteInsideTheSignedRange_FailsSignatureCheck()
    {
        var artifact = BuildPAdESPdf(_leaf);
        var expectedDocumentSha256 = ExpectedPAdESDocumentSha256(artifact); // pinned before tampering
        // Index 10 sits inside the fixed "%PDF-1.7\n1 0 obj\n<< /Type ..." prefix — well before the
        // /Contents hex gap on any fixture size, and well after the "%PDF-" magic bytes IsPdf checks, so
        // this exercises signature-over-ByteRange-content tamper detection specifically, not the PDF/CMS
        // dispatch itself.
        artifact[10] ^= 0xFF;
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, expectedDocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
    }

    [Fact]
    public async Task VerifyAsync_APAdESSignatureOverADifferentDocumentThanThePinnedHash_FailsAsDocumentHashMismatch()
    {
        var artifact = BuildPAdESPdf(_leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, OtherDocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_document_hash_mismatch", outcome.FailureReason);
    }

    // Guards the incremental-update/"shadow attack" class against PDF signatures end-to-end (extractor-
    // level coverage lives in PAdESSignatureExtractorTests): FilesystemSignedArtifactStore persists the
    // FULL submitted artifact as the durable legal record, so bytes appended after a validly-signed
    // ByteRange must not verify — otherwise an attacker with any validly-signed PAdES PDF could append a
    // new, unsigned revision (changed page content, a swapped form value) that rides along as "verified".
    [Fact]
    public async Task VerifyAsync_APAdESArtifactWithBytesAppendedAfterTheSignedRange_Fails()
    {
        var artifact = BuildPAdESPdf(_leaf);
        var expectedDocumentSha256 = ExpectedPAdESDocumentSha256(artifact); // pinned before the trailing bytes are appended
        var withTrailingBytes = artifact.Concat("\n%unsigned incremental update\n"u8.ToArray()).ToArray();
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(withTrailingBytes, signer, expectedDocumentSha256, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_pades_byterange_mismatch", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_APAdESArtifactWithNoSigningTimeAttribute_FailsRatherThanSubstitutingVerificationTime()
    {
        var artifact = BuildPAdESPdf(_leaf, includeSigningTime: false);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, ExpectedPAdESDocumentSha256(artifact), CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_signing_time_missing", outcome.FailureReason);
        Assert.Null(outcome.SignedAt);
    }

    [Fact]
    public void Provider_IsFileKey()
    {
        var verifier = new FileKeyVerifier(Options.Create(new FileKeyVerifierOptions()));

        Assert.Equal(SignatureProvider.FileKey, verifier.Provider);
    }

    // The hash the verifier itself would compute over a PAdES artifact's ByteRange-selected content —
    // derived through the same PAdESSignatureExtractor it uses internally, rather than duplicating its
    // byte-selection math, so this can't silently drift from what VerifyAsync actually hashes.
    private static string ExpectedPAdESDocumentSha256(byte[] pdfArtifact)
    {
        Assert.True(PAdESSignatureExtractor.TryExtract(pdfArtifact, out var signedContent, out _, out _));
        return Convert.ToHexStringLower(SHA256.HashData(signedContent));
    }

    private static FileKeyVerifier BuildVerifier(X509Certificate2 trustedRoot)
    {
        var pem = trustedRoot.ExportCertificatePem();
        return new FileKeyVerifier(Options.Create(new FileKeyVerifierOptions { TrustedCertificatesPem = [pem] }));
    }

    private static (X509Certificate2 Root, X509Certificate2 Leaf) BuildCertificateChain()
    {
        var root = BuildRoot("CN=Test Qualified ЦСК Root");

        using var leafKey = RSA.Create(2048);
        var leafRequest = new CertificateRequest(
            $"CN=Тестовий Підписант, SERIALNUMBER={TaxId}", leafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        leafRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, false));
        leafRequest.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, false));

        var serial = new byte[8];
        RandomNumberGenerator.Fill(serial);
        using var leafCertPublicOnly = leafRequest.Create(
            root, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1), serial);

        var leaf = leafCertPublicOnly.CopyWithPrivateKey(leafKey);
        return (root, leaf);
    }

    private static X509Certificate2 BuildRoot(string subjectName)
    {
        using var rootKey = RSA.Create(2048);
        var rootRequest = new CertificateRequest(subjectName, rootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(
            X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));

        return rootRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
    }

    private static byte[] SignEnvelopingCms(byte[] content, X509Certificate2 signerCertificate)
    {
        var contentInfo = new ContentInfo(content);
        var cms = new SignedCms(contentInfo, detached: false);
        var signer = new CmsSigner(signerCertificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(DateTime.UtcNow));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    // The optional half of CAdES-BES: no Pkcs9SigningTime signed attribute at all — a real ЦСК tool is
    // free to omit it, so this is a reachable artifact shape, not a synthetic one.
    private static byte[] SignEnvelopingCmsWithoutSigningTime(byte[] content, X509Certificate2 signerCertificate)
    {
        var contentInfo = new ContentInfo(content);
        var cms = new SignedCms(contentInfo, detached: false);
        var signer = new CmsSigner(signerCertificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

    // Builds a byte-accurate PAdES fixture the same two-phase way a real signing tool does: lay out the
    // file with fixed-width placeholders for /ByteRange and /Contents first (so patching in the real
    // values afterward never shifts any offset), THEN sign exactly the bytes the placeholders' own
    // positions select, THEN patch the real ByteRange numbers and the real signature's hex into the
    // reserved placeholders. PAdESSignatureExtractorTests covers the extraction contract itself in
    // isolation; this exercises it through FileKeyVerifier.VerifyAsync with a real detached CMS signature.
    private static byte[] BuildPAdESPdf(X509Certificate2 signerCertificate, bool includeSigningTime = true)
    {
        const int ByteRangeFieldWidth = 10;
        const int ContentsHexCapacity = 8000; // generous headroom over a typical RSA-2048 + one-cert CMS

        const string Prefix =
            "%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\n2 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite " +
            "/SubFilter /adbe.pkcs7.detached /ByteRange [";
        const string Middle = "] /Contents <";
        const string Suffix = "> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n";

        var byteRangeNumbersOffset = Encoding.Latin1.GetByteCount(Prefix);
        var byteRangePlaceholder = string.Join(" ", Enumerable.Repeat(new string('0', ByteRangeFieldWidth), 4));
        var withoutContents = Prefix + byteRangePlaceholder + Middle;
        var hexStart = Encoding.Latin1.GetByteCount(withoutContents);
        var full = withoutContents + new string('0', ContentsHexCapacity) + Suffix;
        var bytes = Encoding.Latin1.GetBytes(full);
        var hexEnd = hexStart + ContentsHexCapacity;

        var offset1 = 0;
        var length1 = hexStart;
        var offset2 = hexEnd;
        var length2 = bytes.Length - hexEnd;

        var actualByteRange = string.Join(" ", new[] { offset1, length1, offset2, length2 }
            .Select(n => n.ToString().PadLeft(ByteRangeFieldWidth, '0')));
        var actualByteRangeBytes = Encoding.Latin1.GetBytes(actualByteRange);
        Buffer.BlockCopy(actualByteRangeBytes, 0, bytes, byteRangeNumbersOffset, actualByteRangeBytes.Length);

        var signedContent = new byte[length1 + length2];
        Buffer.BlockCopy(bytes, offset1, signedContent, 0, length1);
        Buffer.BlockCopy(bytes, offset2, signedContent, length1, length2);

        var cms = new SignedCms(new ContentInfo(signedContent), detached: true);
        var signer = new CmsSigner(signerCertificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        if (includeSigningTime)
            signer.SignedAttributes.Add(new Pkcs9SigningTime(DateTime.UtcNow));
        cms.ComputeSignature(signer);
        var cmsDer = cms.Encode();

        var hex = Convert.ToHexString(cmsDer);
        if (hex.Length > ContentsHexCapacity)
            throw new InvalidOperationException(
                $"Test fixture Contents capacity ({ContentsHexCapacity}) is smaller than the real signature ({hex.Length} hex chars) — widen ContentsHexCapacity.");
        var hexBytes = Encoding.Latin1.GetBytes(hex);
        Buffer.BlockCopy(hexBytes, 0, bytes, hexStart, hexBytes.Length);
        // The remaining reserved hex chars stay '0' padding, exactly as a real Adobe-style signing tool
        // leaves them — SignedCms.Decode reads only the DER SEQUENCE's own declared length and stops.

        return bytes;
    }
}
