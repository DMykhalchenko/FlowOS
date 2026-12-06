// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.SignInProviders;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-321 — what «no row» means for a provider: the two that already sign people in are verified, Facebook is not.
public sealed class SignInProviderDefaultsTests
{
    [Theory]
    [InlineData(SignInProviderKind.Google, true)]
    [InlineData(SignInProviderKind.Telegram, true)]
    [InlineData(SignInProviderKind.Facebook, false)]
    public void WithoutARow_AProviderIsVerifiedOnlyWhereItAlreadySignsPeopleIn(SignInProviderKind provider, bool expected) =>
        Assert.Equal(expected, SignInProviderDefaults.VerifiedWithoutRow(provider));
}
