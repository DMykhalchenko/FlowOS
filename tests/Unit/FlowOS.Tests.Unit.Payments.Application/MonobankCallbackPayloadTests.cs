// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #10905 (audit A, B10) — the webhook body is parsed BEFORE the signature is checked, by an anonymous caller. A field of an unexpected JSON type used to
// make GetString() throw, which is a 500 on the endpoint (and the replay sweep threw on it every tick).
public sealed class MonobankCallbackPayloadTests
{
    [Fact]
    public void ANumericStatus_DoesNotThrow_AndIsReadAsItsText()
    {
        var parsed = MonobankCallbackPayload.TryParse("{\"invoiceId\":\"inv-1\",\"status\":1}", out var payload);

        Assert.True(parsed);
        Assert.Equal("1", payload!.Status);
    }

    [Fact]
    public void ANumericErrCode_IsKeptAsItsText()
    {
        var parsed = MonobankCallbackPayload.TryParse("{\"invoiceId\":\"inv-1\",\"status\":\"failure\",\"errCode\":63}", out var payload);

        Assert.True(parsed);
        Assert.Equal("63", payload!.FailureCode);
    }

    [Theory]
    [InlineData("{\"invoiceId\":{\"a\":1},\"status\":\"success\"}")]
    [InlineData("{\"invoiceId\":\"inv-1\",\"status\":[\"success\"]}")]
    [InlineData("{\"invoiceId\":true,\"status\":\"success\"}")]
    public void AnIdentifyingFieldThatIsNotAScalar_MakesTheBodyUnusable_WithoutThrowing(string body)
        => Assert.False(MonobankCallbackPayload.TryParse(body, out _));

    [Fact]
    public void AnOptionalWalletFieldOfTheWrongType_IsAbsent_NotAThrow()
    {
        var parsed = MonobankCallbackPayload.TryParse(
            "{\"invoiceId\":\"inv-1\",\"status\":\"success\",\"walletData\":{\"cardToken\":{\"x\":1},\"status\":\"created\"}}", out var payload);

        Assert.True(parsed);
        Assert.Null(payload!.WalletCardToken);
        Assert.Equal("created", payload.WalletStatus);
    }

    [Fact]
    public void AWellFormedBody_StillParsesAsBefore()
    {
        var parsed = MonobankCallbackPayload.TryParse("{\"invoiceId\":\"inv-1\",\"status\":\"success\"}", out var payload);

        Assert.True(parsed);
        Assert.Equal("inv-1", payload!.InvoiceId);
        Assert.Equal("success", payload.Status);
        Assert.Null(payload.FailureCode);
    }
}
