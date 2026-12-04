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
        Assert.Equal(DomainErrorCodes.SignIn.PrimaryWay, SignInWays.PrimaryWayKey);
    }

    [Theory]
    [InlineData("uk", SignInWays.LastWayKey)]
    [InlineData("en", SignInWays.LastWayKey)]
    [InlineData("uk", SignInWays.PrimaryWayKey)]
    [InlineData("en", SignInWays.PrimaryWayKey)]
    public void TheRefusal_HasASentence_InBothLanguages(string culture, string key)
    {
        Assert.True(DomainErrorLocalizer.TryLocalize(key, out var message, culture));
        Assert.False(string.IsNullOrWhiteSpace(message));
    }
}
