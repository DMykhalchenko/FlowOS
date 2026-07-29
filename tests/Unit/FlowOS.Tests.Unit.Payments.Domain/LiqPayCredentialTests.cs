using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #3392 — the two-part LiqPay credential (private key + public key) carried through the single-column
// ProviderCredential by encoding it into one opaque plaintext string, the same trick
// PrivatBankTerminalCredential uses. Decode is deliberately lenient (unlike PrivatBank's strict Decode):
// a pre-#3392 connection stored the bare private key with no public key concept, so that legacy shape
// must decode to a private-key-only credential instead of throwing on every existing connection.
public sealed class LiqPayCredentialTests
{
    [Fact]
    public void Encode_Then_Decode_RoundTrips_BothParts()
    {
        var credential = LiqPayCredential.Create("sandbox_private_abc", "sandbox_i00000000");

        var decoded = LiqPayCredential.Decode(credential.Encode());

        Assert.Equal("sandbox_private_abc", decoded.PrivateKey);
        Assert.Equal("sandbox_i00000000", decoded.PublicKey);
    }

    [Fact]
    public void Create_Trims_Both_Parts()
    {
        var credential = LiqPayCredential.Create("  sandbox_private_abc  ", "  sandbox_i00000000  ");

        Assert.Equal("sandbox_private_abc", credential.PrivateKey);
        Assert.Equal("sandbox_i00000000", credential.PublicKey);
    }

    [Theory]
    [InlineData("", "sandbox_i00000000")]
    [InlineData("sandbox_private_abc", "")]
    [InlineData("   ", "sandbox_i00000000")]
    [InlineData("sandbox_private_abc", "   ")]
    public void Create_Rejects_A_Missing_Part(string privateKey, string publicKey)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => LiqPayCredential.Create(privateKey, publicKey));
        Assert.Equal("payment.liqpay_credential_invalid", ex.Message);
    }

    // A connection made before #3392 stored the bare private key — not JSON. Decode must treat it as
    // private-key-only rather than throwing, so an existing connection doesn't break at decode time;
    // GenerateLiqPayCheckoutHandler is what refuses the checkout for the missing public key.
    [Fact]
    public void Decode_TreatsLegacyPlainString_AsPrivateKeyOnly()
    {
        var decoded = LiqPayCredential.Decode("sandbox_private_abc");

        Assert.Equal("sandbox_private_abc", decoded.PrivateKey);
        Assert.Equal(string.Empty, decoded.PublicKey);
    }

    [Fact]
    public void ToString_Is_Redacted_Never_Leaks_The_Key()
    {
        var credential = LiqPayCredential.Create("sandbox_private_secret", "sandbox_i00000000");

        Assert.Equal("[REDACTED]", credential.ToString());
        Assert.DoesNotContain("sandbox_private_secret", $"{credential}");
    }
}
