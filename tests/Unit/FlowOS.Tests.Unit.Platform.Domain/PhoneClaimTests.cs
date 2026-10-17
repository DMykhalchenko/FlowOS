// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-365 (#7378) — the pending claim of a number by a letter: single-use, 24 hours, and it knows WHY a link fails.
public sealed class PhoneClaimTests
{
    private static readonly AccountPhoneKey Phone = AccountPhoneKey.Create("+380671112233");
    private static readonly DateTimeOffset Now = new(2026, 10, 18, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ANewClaim_IsValidForItsOwnNonce_UntilTheLifetimeEnds()
    {
        var claim = PhoneClaim.Issue(Phone, Now);

        Assert.Equal(PhoneClaimStanding.Valid, claim.StandingOf(claim.Nonce, Now));
        Assert.Equal(PhoneClaimStanding.Valid, claim.StandingOf(claim.Nonce, Now + PhoneClaim.Lifetime));
        Assert.Equal(Now + PhoneClaim.Lifetime, claim.ExpiresAtUtc);
    }

    [Fact]
    public void TheLifetime_IsTwentyFourHours()
    {
        Assert.Equal(TimeSpan.FromHours(24), PhoneClaim.Lifetime);
    }

    [Fact]
    public void AfterTheLifetime_TheLinkIsExpired_NotInvalid()
    {
        var claim = PhoneClaim.Issue(Phone, Now);

        Assert.Equal(PhoneClaimStanding.Expired, claim.StandingOf(claim.Nonce, Now + PhoneClaim.Lifetime + TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void AnAnsweredClaim_IsUsed_ForEitherAnswer_AndAnExpiredAnsweredOneStillSaysUsed()
    {
        var used = PhoneClaim.Issue(Phone, Now).MarkUsed();

        Assert.Equal(PhoneClaimStanding.Used, used.StandingOf(used.Nonce, Now));
        Assert.Equal(PhoneClaimStanding.Used, used.StandingOf(used.Nonce, Now + TimeSpan.FromDays(3)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-the-nonce")]
    public void AnotherNonce_IsInvalid_WhateverTheClaimsState(string? presented)
    {
        var claim = PhoneClaim.Issue(Phone, Now);

        Assert.Equal(PhoneClaimStanding.Invalid, claim.StandingOf(presented, Now));
        Assert.Equal(PhoneClaimStanding.Invalid, claim.MarkUsed().StandingOf(presented, Now));
        Assert.Equal(PhoneClaimStanding.Invalid, claim.StandingOf(presented, Now + TimeSpan.FromDays(3)));
    }

    [Fact]
    public void TwoClaims_DoNotShareANonce()
    {
        Assert.NotEqual(PhoneClaim.Issue(Phone, Now).Nonce, PhoneClaim.Issue(Phone, Now).Nonce);
    }

    [Fact]
    public void ANonce_IsUrlSafe_AndLongEnoughToNotBeGuessed()
    {
        var nonce = PhoneClaim.Issue(Phone, Now).Nonce;

        Assert.True(nonce.Length >= 43);
        Assert.Matches("^[A-Za-z0-9_-]+$", nonce);
    }

    [Fact]
    public void ItSurvivesBeingStored_PendingAndUsed()
    {
        var pending = PhoneClaim.Issue(Phone, Now);

        Assert.True(PhoneClaim.TryParse(pending.Serialize(), out var restored));
        Assert.Equal(pending.Nonce, restored.Nonce);
        Assert.Equal(Phone, restored.Phone);
        Assert.Equal(Now, restored.IssuedAtUtc);
        Assert.False(restored.IsUsed);

        Assert.True(PhoneClaim.TryParse(pending.MarkUsed().Serialize(), out var restoredUsed));
        Assert.True(restoredUsed.IsUsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("v2|pending|n|1|+380671112233")]
    [InlineData("v1|maybe|n|1|+380671112233")]
    [InlineData("v1|pending||1|+380671112233")]
    [InlineData("v1|pending|n|-1|+380671112233")]
    [InlineData("v1|pending|n|1|not-a-phone")]
    [InlineData("v1|pending|n|1|+380671112233|extra")]
    public void AStoredValueThatIsNotAClaim_DoesNotParse(string? stored)
    {
        Assert.False(PhoneClaim.TryParse(stored, out _));
    }
}
