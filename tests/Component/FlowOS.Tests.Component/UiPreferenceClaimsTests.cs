// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Web.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K12: «Звук натискань» is on for everyone; only «off» is stored, as a claim of the account.
public sealed class UiPreferenceClaimsTests
{
    private static ClaimsPrincipal Person(params Claim[] claims) => new(new ClaimsIdentity(claims, "test"));

    [Fact]
    public void AnAccountThatNeverTouchedTheSetting_HasItOn() => Assert.False(UiPreferenceClaims.PressSoundIsOff(Person()));

    [Fact]
    public void TheOffClaim_TurnsItOff() =>
        Assert.True(UiPreferenceClaims.PressSoundIsOff(Person(new Claim(UiPreferenceClaims.PressSound, UiPreferenceClaims.Off))));

    [Fact]
    public void AnyOtherValueOfTheClaim_LeavesItOn() =>
        Assert.False(UiPreferenceClaims.PressSoundIsOff(Person(new Claim(UiPreferenceClaims.PressSound, "on"))));

    [Fact]
    public void NotifySound_AnAccountThatNeverTouchedIt_HasItOn() => Assert.False(UiPreferenceClaims.NotifySoundIsOff(Person()));

    [Fact]
    public void NotifySound_TheOffClaim_TurnsItOff() =>
        Assert.True(UiPreferenceClaims.NotifySoundIsOff(Person(new Claim(UiPreferenceClaims.NotifySound, UiPreferenceClaims.Off))));

    [Fact]
    public void TheTwoSettings_AreIndependent()
    {
        var pressOff = Person(new Claim(UiPreferenceClaims.PressSound, UiPreferenceClaims.Off));
        var notifyOff = Person(new Claim(UiPreferenceClaims.NotifySound, UiPreferenceClaims.Off));

        Assert.False(UiPreferenceClaims.NotifySoundIsOff(pressOff));
        Assert.False(UiPreferenceClaims.PressSoundIsOff(notifyOff));
    }
}
