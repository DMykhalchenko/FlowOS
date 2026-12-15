// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #8701 — a missing mask is stored as nothing, never as a real-looking «0000».
public sealed class MonobankMaskedPanTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("123")]
    public void AMissingOrTooShortMask_HasNoLast4(string? maskedPan)
        => Assert.Equal(string.Empty, MonobankCallbackApplier.ParseMaskedPan(maskedPan).Last4);

    [Fact]
    public void AMaskWithDigits_KeepsTheTrailingFour()
        => Assert.Equal("1902", MonobankCallbackApplier.ParseMaskedPan("444403******1902").Last4);
}
