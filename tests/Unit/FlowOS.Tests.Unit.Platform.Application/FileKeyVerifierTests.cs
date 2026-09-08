// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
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

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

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

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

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

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

        Assert.False(outcome.IsVerified);
    }

    [Fact]
    public async Task VerifyAsync_ATaxIdentifierNotMatchingTheCertificate_Fails()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = BuildVerifier(_root);
        var signer = new SigningIdentity("Хтось Інший", SignerRole.AccountHolder, "0000000000");

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_signer_identity_mismatch", outcome.FailureReason);
    }

    [Fact]
    public async Task VerifyAsync_NoTrustedCertificatesConfigured_Fails()
    {
        var artifact = SignEnvelopingCms(Document, _leaf);
        var verifier = new FileKeyVerifier(Options.Create(new FileKeyVerifierOptions()));
        var signer = new SigningIdentity("Тестовий Підписант", SignerRole.AccountHolder, TaxId);

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

        Assert.False(outcome.IsVerified);
        Assert.Equal("platform.signing.filekey_trust_store_not_configured", outcome.FailureReason);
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

        var verifier = BuildVerifier(_root); // trust store is irrelevant here — the gate fires before chain building
        var signer = new SigningIdentity("Тест Тестович", SignerRole.AccountHolder, null);

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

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

        var outcome = await verifier.VerifyAsync(artifact, signer, CancellationToken.None);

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
}
