// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Application.Signing;
using Microsoft.Extensions.Options;

namespace FlowOS.BuildingBlocks.Infrastructure.Signing;

// #4361 (DEC-089) — ECDSA P-256 / SHA-256 via the BCL (System.Security.Cryptography): a standard,
// already-vetted scheme, not bespoke crypto. Signature format is the fixed-length IEEE P1363
// encoding (not DER) so a third-party verifier gets a plain concatenated r||s byte string without
// needing an ASN.1 parser.
internal sealed class EcdsaExportSigner : IExportSigner
{
    private readonly PlatformSigningOptions _options;

    public EcdsaExportSigner(IOptions<PlatformSigningOptions> options) => _options = options.Value;

    public PlatformSignature Sign(ReadOnlySpan<byte> payload)
    {
        if (string.IsNullOrWhiteSpace(_options.ActiveKeyId))
            throw new InvalidOperationException("Trust:Signing:ActiveKeyId is not configured.");

        var key = FindKey(_options.ActiveKeyId)
            ?? throw new InvalidOperationException(
                $"Trust:Signing:Keys has no entry for active key '{_options.ActiveKeyId}'.");

        if (string.IsNullOrWhiteSpace(key.PrivateKeyPem))
            throw new InvalidOperationException(
                $"Trust:Signing key '{key.Id}' has no private key — it is retired/public-only and cannot sign.");

        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(key.PrivateKeyPem);
        var signature = ecdsa.SignData(payload, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return new PlatformSignature(key.Id, Convert.ToBase64String(signature));
    }

    public bool Verify(ReadOnlySpan<byte> payload, PlatformSignature signature)
    {
        var key = FindKey(signature.KeyId);
        if (key is null)
            return false;

        byte[] signatureBytes;
        try
        {
            signatureBytes = Convert.FromBase64String(signature.SignatureBase64);
        }
        catch (FormatException)
        {
            return false;
        }

        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(key.PublicKeyPem);
        return ecdsa.VerifyData(payload, signatureBytes, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private PlatformSigningKeyOptions? FindKey(string keyId) =>
        _options.Keys.Find(k => k.Id == keyId);
}
