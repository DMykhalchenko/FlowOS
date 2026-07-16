using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #2870 — the two-part PrivatBank Terminal (NFC POS) credential (clid + signing key) carried through the
// single-column ProviderCredential by encoding it into one opaque plaintext string. These guard the
// round-trip and the "both parts required" invariant, and that ToString never leaks the signing key.
public sealed class PrivatBankTerminalCredentialTests
{
    [Fact]
    public void Encode_Then_Decode_RoundTrips_BothParts()
    {
        var credential = PrivatBankTerminalCredential.Create("4444555566", "sk_live_abc123");

        var decoded = PrivatBankTerminalCredential.Decode(credential.Encode());

        Assert.Equal("4444555566", decoded.Clid);
        Assert.Equal("sk_live_abc123", decoded.SigningKey);
    }

    [Fact]
    public void Create_Trims_Both_Parts()
    {
        var credential = PrivatBankTerminalCredential.Create("  4444555566  ", "  sk_live_abc123  ");

        Assert.Equal("4444555566", credential.Clid);
        Assert.Equal("sk_live_abc123", credential.SigningKey);
    }

    [Theory]
    [InlineData("", "sk_live_abc123")]
    [InlineData("4444555566", "")]
    [InlineData("   ", "sk_live_abc123")]
    [InlineData("4444555566", "   ")]
    public void Create_Rejects_A_Missing_Part(string clid, string signingKey)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PrivatBankTerminalCredential.Create(clid, signingKey));
        Assert.Equal("payment.privatbank_credential_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"clid\":\"4444555566\"}")]
    [InlineData("{\"clid\":\"\",\"signingKey\":\"k\"}")]
    public void Decode_Rejects_Malformed_Or_Incomplete_Payload(string encoded)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => PrivatBankTerminalCredential.Decode(encoded));
        Assert.Equal("payment.privatbank_credential_invalid", ex.Message);
    }

    [Fact]
    public void ToString_Is_Redacted_Never_Leaks_The_Key()
    {
        var credential = PrivatBankTerminalCredential.Create("4444555566", "sk_live_secret");

        Assert.Equal("[REDACTED]", credential.ToString());
        Assert.DoesNotContain("sk_live_secret", $"{credential}");
    }
}
