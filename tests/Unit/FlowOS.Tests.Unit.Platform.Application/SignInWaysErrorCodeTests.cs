// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// The domain cannot reference DomainErrorCodes, so the code is written twice (#7538); this holds the two equal and the sentence present in both languages.
public sealed class SignInWaysErrorCodeTests
{
    [Fact]
    public void TheDomainKey_IsTheSharedCode()
    {
        Assert.Equal(DomainErrorCodes.SignIn.LastWay, SignInWays.LastWayKey);
    }

    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void TheLastWayRefusal_HasASentence_InBothLanguages(string culture)
    {
        Assert.True(DomainErrorLocalizer.TryLocalize(SignInWays.LastWayKey, out var message, culture));
        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}
