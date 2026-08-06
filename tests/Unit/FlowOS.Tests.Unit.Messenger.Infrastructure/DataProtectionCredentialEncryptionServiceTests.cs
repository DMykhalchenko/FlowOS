using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #3707 DoD: "PageAccessToken encrypted at rest; verified no plaintext token appears in ... EF
// change-tracking snapshots". EphemeralDataProtectionProvider is the real DataProtection stack (same
// Protect/Unprotect machinery as production, minus persisting keys to disk) — not a hand-rolled fake,
// so these assertions hold against the actual algorithm.
public sealed class DataProtectionCredentialEncryptionServiceTests
{
    private static readonly TenantId TenantA = new(Guid.NewGuid());
    private static readonly TenantId TenantB = new(Guid.NewGuid());

    private static DataProtectionCredentialEncryptionService Make() =>
        new(new EphemeralDataProtectionProvider());

    [Fact]
    public void Encrypt_NeverReturnsThePlaintext()
    {
        var service = Make();
        const string token = "EAABsbCS1..."; // shape of a real Meta page access token

        var ciphertext = service.Encrypt(token, TenantA);

        Assert.NotEqual(token, ciphertext);
        Assert.DoesNotContain(token, ciphertext);
    }

    [Fact]
    public void Decrypt_OfWhatEncryptReturned_RecoversTheOriginalToken()
    {
        var service = Make();
        const string token = "page-access-token-value";

        var ciphertext = service.Encrypt(token, TenantA);
        var recovered = service.Decrypt(ciphertext, TenantA);

        Assert.Equal(token, recovered);
    }

    // Purpose-string tenant scoping (#3707): a ciphertext encrypted for one tenant must not decrypt
    // under another tenant's purpose, even against the SAME underlying key ring/provider instance.
    [Fact]
    public void Decrypt_UnderADifferentTenantsPurpose_Fails()
    {
        var service = Make();
        var ciphertext = service.Encrypt("token", TenantA);

        Assert.Throws<CryptographicException>(() => service.Decrypt(ciphertext, TenantB));
    }

    // MessengerDbContext maps PageAccessToken with HasMaxLength(1024). A real Meta page access token
    // is ~190-250 chars; this pins that the encrypted form still fits the column instead of silently
    // truncating (which Encrypt/Decrypt would never catch — only a save to a real database would).
    [Fact]
    public void Encrypt_OfARealisticLengthToken_FitsTheStoredColumnWidth()
    {
        var service = Make();
        var realisticToken = new string('a', 250);

        var ciphertext = service.Encrypt(realisticToken, TenantA);

        Assert.True(ciphertext.Length <= 1024, $"ciphertext was {ciphertext.Length} chars, column is 1024");
    }
}
