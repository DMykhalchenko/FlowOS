// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #11072 — the provider's mask is the only thing read; an unusable one is «not disclosed», never a guess.
public sealed class CardLastDigitsTests
{
    [Fact]
    public void MonobankBody_WithAMaskedPan_GivesTheLastFour()
        => Assert.Equal("1902", CardLastDigits.FromMonobankBody("""{"invoiceId":"i","status":"success","paymentInfo":{"maskedPan":"444403******1902"}}"""));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"invoiceId":"i","status":"success"}""")]
    [InlineData("""{"paymentInfo":{}}""")]
    [InlineData("""{"paymentInfo":{"maskedPan":null}}""")]
    [InlineData("""{"paymentInfo":{"maskedPan":19021902}}""")]
    [InlineData("""{"paymentInfo":{"maskedPan":"444403******19*2"}}""")]
    [InlineData("""{"paymentInfo":{"maskedPan":"90"}}""")]
    public void MonobankBody_WithoutAUsableMask_GivesNothing(string body)
        => Assert.Null(CardLastDigits.FromMonobankBody(body));

    [Fact]
    public void LiqPayMask_GivesOnlyTheTwoDigitsItDiscloses()
        => Assert.Equal("50", CardLastDigits.FromLiqPayMask("473118*50"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5")]
    [InlineData("473118**")]
    public void LiqPayMask_WithoutAUsableMask_GivesNothing(string? mask)
        => Assert.Null(CardLastDigits.FromLiqPayMask(mask));
}
