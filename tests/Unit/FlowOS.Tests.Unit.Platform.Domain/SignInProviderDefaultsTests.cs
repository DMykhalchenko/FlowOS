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

    [Fact]
    public void AProviderVerifiedByDefault_IsWithdrawnByAFirstRowAlreadyWithdrawn()
    {
        var at = new DateTimeOffset(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

        var row = SignInProviderVerification.Withdrawn(SignInProviderKind.Google, "  Google suspended the OAuth client  ", at);

        Assert.Equal((SignInProviderKind.Google, false, "Google suspended the OAuth client", at), (row.Provider, row.IsVerified, row.Reason, row.ChangedAtUtc));
    }

    [Fact]
    public void AProviderNotVerifiedByDefault_HasNothingToWithdraw()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SignInProviderVerification.Withdrawn(SignInProviderKind.Facebook, "Meta switched the app back", DateTimeOffset.MinValue));

        Assert.Equal(SignInProviderErrors.NotVerified, ex.Message);
    }

    [Fact]
    public void AWithdrawalWithoutAReason_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SignInProviderVerification.Withdrawn(SignInProviderKind.Telegram, "short", DateTimeOffset.MinValue));

        Assert.Equal(SignInProviderErrors.ReasonRequired, ex.Message);
    }
}
