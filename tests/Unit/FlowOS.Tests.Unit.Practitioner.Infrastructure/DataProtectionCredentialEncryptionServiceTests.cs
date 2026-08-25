// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Infrastructure;

// #4415 DoD: encrypt/decrypt round-trip, a corrupted/undecryptable ciphertext failure path, and actor
// isolation. EphemeralDataProtectionProvider is the real DataProtection stack (same Protect/Unprotect
// machinery as production, minus persisting keys to disk) — not a hand-rolled fake, so these assertions
// hold against the actual algorithm.
public sealed class DataProtectionCredentialEncryptionServiceTests
{
    private static readonly PlatformActorId ActorA = new(Guid.NewGuid());
    private static readonly PlatformActorId ActorB = new(Guid.NewGuid());

    private static DataProtectionCredentialEncryptionService Make() =>
        new(new EphemeralDataProtectionProvider());

    [Fact]
    public void Encrypt_NeverReturnsThePlaintext()
    {
        var service = Make();
        const string token = "ya29.a0AfH6SMC..."; // shape of a real Google OAuth refresh token

        var ciphertext = service.Encrypt(token, ActorA);

        Assert.NotEqual(token, ciphertext);
        Assert.DoesNotContain(token, ciphertext);
    }

    [Fact]
    public void Decrypt_OfWhatEncryptReturned_RecoversTheOriginalToken()
    {
        var service = Make();
        const string token = "refresh-token-value";

        var ciphertext = service.Encrypt(token, ActorA);
        var recovered = service.Decrypt(ciphertext, ActorA);

        Assert.Equal(token, recovered);
    }

    // Purpose-string actor scoping: a ciphertext encrypted for one practitioner must not decrypt under
    // another practitioner's purpose, even against the SAME underlying key ring/provider instance.
    [Fact]
    public void Decrypt_UnderADifferentActorsPurpose_Fails()
    {
        var service = Make();
        var ciphertext = service.Encrypt("token", ActorA);

        Assert.Throws<CryptographicException>(() => service.Decrypt(ciphertext, ActorB));
    }

    // A stored ciphertext that has been truncated or otherwise corrupted (bit rot, a bad migration, a
    // manual DB edit) must fail loudly rather than return garbage silently mistaken for a real token.
    [Fact]
    public void Decrypt_OfCorruptedCiphertext_ThrowsRatherThanReturningGarbage()
    {
        var service = Make();
        var ciphertext = service.Encrypt("token", ActorA);
        var corrupted = ciphertext[..^4];

        Assert.Throws<CryptographicException>(() => service.Decrypt(corrupted, ActorA));
    }

    [Fact]
    public void Encrypt_RejectsNullOrWhitespacePlaintext()
    {
        var service = Make();

        Assert.Throws<ArgumentException>(() => service.Encrypt("   ", ActorA));
    }

    [Fact]
    public void Decrypt_RejectsNullOrWhitespaceCiphertext()
    {
        var service = Make();

        Assert.Throws<ArgumentException>(() => service.Decrypt(string.Empty, ActorA));
    }
}
