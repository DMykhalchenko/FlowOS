// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Application.Signing;
using FlowOS.BuildingBlocks.Infrastructure.Signing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Infrastructure.Signing;

public sealed class EcdsaExportSignerTests
{
    private static readonly byte[] Payload = Encoding.UTF8.GetBytes("""{"actorRef":"a1","entryCount":3}""");

    [Fact]
    public void Sign_ThenVerify_RoundTripsUnderTheActiveKey()
    {
        var (privatePem, publicPem) = GenerateKeyPair();
        var signer = CreateSigner(activeKeyId: "k1", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = privatePem, PublicKeyPem = publicPem },
        ]);

        var signature = signer.Sign(Payload);

        Assert.Equal("k1", signature.KeyId);
        Assert.True(signer.Verify(Payload, signature));
    }

    [Fact]
    public void Verify_RejectsATamperedPayload()
    {
        var (privatePem, publicPem) = GenerateKeyPair();
        var signer = CreateSigner(activeKeyId: "k1", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = privatePem, PublicKeyPem = publicPem },
        ]);

        var signature = signer.Sign(Payload);

        Assert.False(signer.Verify(Encoding.UTF8.GetBytes("""{"actorRef":"a1","entryCount":4}"""), signature));
    }

    [Fact]
    public void Verify_RejectsAnUnknownKeyId()
    {
        var (privatePem, publicPem) = GenerateKeyPair();
        var signer = CreateSigner(activeKeyId: "k1", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = privatePem, PublicKeyPem = publicPem },
        ]);

        var signature = signer.Sign(Payload);
        var forged = new PlatformSignature("unknown-key", signature.SignatureBase64);

        Assert.False(signer.Verify(Payload, forged));
    }

    [Fact]
    public void RotatingTheActiveKey_StillVerifiesASignatureFromTheRetiredKey()
    {
        var (oldPrivatePem, oldPublicPem) = GenerateKeyPair();
        var (newPrivatePem, newPublicPem) = GenerateKeyPair();

        var beforeRotation = CreateSigner(activeKeyId: "k1", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = oldPrivatePem, PublicKeyPem = oldPublicPem },
        ]);
        var oldSignature = beforeRotation.Sign(Payload);

        // Rotation: k2 becomes active; k1's private key is blanked (retired) but its public key stays
        // resolvable, exactly as an operator would edit Trust:Signing in config.
        var afterRotation = CreateSigner(activeKeyId: "k2", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = null, PublicKeyPem = oldPublicPem },
            new PlatformSigningKeyOptions { Id = "k2", PrivateKeyPem = newPrivatePem, PublicKeyPem = newPublicPem },
        ]);

        Assert.True(afterRotation.Verify(Payload, oldSignature));

        var newSignature = afterRotation.Sign(Payload);
        Assert.Equal("k2", newSignature.KeyId);
        Assert.True(afterRotation.Verify(Payload, newSignature));
    }

    [Fact]
    public void Sign_ThrowsWhenNoActiveKeyIsConfigured()
    {
        var signer = CreateSigner(activeKeyId: null, keys: []);

        Assert.Throws<InvalidOperationException>(() => signer.Sign(Payload));
    }

    [Fact]
    public void Sign_ThrowsWhenTheActiveKeyHasNoPrivateKey()
    {
        var (_, publicPem) = GenerateKeyPair();
        var signer = CreateSigner(activeKeyId: "k1", keys:
        [
            new PlatformSigningKeyOptions { Id = "k1", PrivateKeyPem = null, PublicKeyPem = publicPem },
        ]);

        Assert.Throws<InvalidOperationException>(() => signer.Sign(Payload));
    }

    private static IExportSigner CreateSigner(string? activeKeyId, List<PlatformSigningKeyOptions> keys)
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();
        services.AddPlatformSigning(configuration);
        services.Configure<PlatformSigningOptions>(o =>
        {
            o.ActiveKeyId = activeKeyId;
            o.Keys = keys;
        });
        return services.BuildServiceProvider().GetRequiredService<IExportSigner>();
    }

    private static (string PrivatePem, string PublicPem) GenerateKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ecdsa.ExportECPrivateKeyPem(), ecdsa.ExportSubjectPublicKeyInfoPem());
    }
}
