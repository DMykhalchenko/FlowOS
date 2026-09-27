// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #6406 — the monobank Tap-to-Phone credential (merchant X-Token + MT terminal id) carried through the
// single-column ProviderCredential as one opaque encoded string, the PrivatBankTerminalCredential shape.
// Guards the round-trip, "both parts required", the MT terminal-id shape, and that ToString never leaks
// the merchant token.
public sealed class MonobankTerminalCredentialTests
{
    [Fact]
    public void Encode_Then_Decode_RoundTrips_BothParts()
    {
        var credential = MonobankTerminalCredential.Create("uXmerchantToken", "MT012345");

        var decoded = MonobankTerminalCredential.Decode(credential.Encode());

        Assert.Equal("uXmerchantToken", decoded.MerchantToken);
        Assert.Equal("MT012345", decoded.TerminalId);
    }

    // The terminal id is what the charge deeplink names verbatim; monobank writes it upper-case (MT…), so a
    // lower-case paste is normalised rather than stored as a second spelling of the same terminal.
    [Fact]
    public void Create_Trims_BothParts_And_Uppercases_TheTerminalId()
    {
        var credential = MonobankTerminalCredential.Create("  uXmerchantToken  ", "  mt012345  ");

        Assert.Equal("uXmerchantToken", credential.MerchantToken);
        Assert.Equal("MT012345", credential.TerminalId);
    }

    [Theory]
    [InlineData("", "MT012345")]
    [InlineData("   ", "MT012345")]
    [InlineData("uXmerchantToken", "")]
    [InlineData("uXmerchantToken", "   ")]
    public void Create_Rejects_A_Missing_Part(string token, string terminalId)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MonobankTerminalCredential.Create(token, terminalId));
        Assert.Equal("payment.monobank_terminal_credential_invalid", ex.Message);
    }

    // A PrivatBank clid or a bare "MT" would otherwise connect and fail only at the first charge.
    [Theory]
    [InlineData("4444555566")]
    [InlineData("MT")]
    [InlineData("TM012345")]
    public void Create_Rejects_A_TerminalId_That_Is_Not_A_Monobank_T2P_Id(string terminalId)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MonobankTerminalCredential.Create("uXmerchantToken", terminalId));
        Assert.Equal("payment.monobank_terminal_credential_invalid", ex.Message);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"MerchantToken\":\"uXmerchantToken\"}")]
    [InlineData("{\"MerchantToken\":\"\",\"TerminalId\":\"MT012345\"}")]
    [InlineData("{\"MerchantToken\":\"uXmerchantToken\",\"TerminalId\":\"4444555566\"}")]
    public void Decode_Rejects_Malformed_Or_Incomplete_Payload(string encoded)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => MonobankTerminalCredential.Decode(encoded));
        Assert.Equal("payment.monobank_terminal_credential_invalid", ex.Message);
    }

    [Fact]
    public void ToString_Is_Redacted_Never_Leaks_The_Token()
    {
        var credential = MonobankTerminalCredential.Create("uXsecretToken", "MT012345");

        Assert.Equal("[REDACTED]", credential.ToString());
        Assert.DoesNotContain("uXsecretToken", $"{credential}");
    }
}
