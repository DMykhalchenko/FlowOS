// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// DEC-295 item 1 (D33-S1, #7538) — any way but the last can be removed; the Telegram binding included.
public sealed class SignInWaysTests
{
    private static readonly SignInWays None = new(PhoneConfirmed: false, Passkeys: 0, Telegram: false, Google: false, Facebook: false, EmailAndPassword: false);

    [Fact]
    public void Count_AddsEveryWay_EachPasskeyOnItsOwn()
    {
        var all = new SignInWays(PhoneConfirmed: true, Passkeys: 2, Telegram: true, Google: true, Facebook: true, EmailAndPassword: true);

        Assert.Equal(7, all.Count);
        Assert.Equal(0, None.Count);
    }

    [Fact]
    public void TheOnlyWay_CannotBeRemoved_WhicheverItIs()
    {
        Assert.False((None with { Telegram = true }).CanRemove(SignInWay.Telegram));
        Assert.False((None with { Passkeys = 1 }).CanRemove(SignInWay.Passkey));
        Assert.False((None with { Google = true }).CanRemove(SignInWay.Google));
        Assert.False((None with { Facebook = true }).CanRemove(SignInWay.Facebook));
        Assert.False((None with { EmailAndPassword = true }).CanRemove(SignInWay.EmailAndPassword));
    }

    [Fact]
    public void TelegramBesideAnotherWay_CanBeRemoved()
    {
        Assert.True((None with { Telegram = true, Google = true }).CanRemove(SignInWay.Telegram));
        Assert.True((None with { Telegram = true, PhoneConfirmed = true }).CanRemove(SignInWay.Telegram));
        Assert.True((None with { Telegram = true, Passkeys = 1 }).CanRemove(SignInWay.Telegram));
    }

    [Fact]
    public void OneOfTwoPasskeys_CanBeRemoved_TheLastOneOnlyBesideAnotherWay()
    {
        Assert.True((None with { Passkeys = 2 }).CanRemove(SignInWay.Passkey));
        Assert.False((None with { Passkeys = 1 }).CanRemove(SignInWay.Passkey));
        Assert.True((None with { Passkeys = 1, PhoneConfirmed = true }).CanRemove(SignInWay.Passkey));
    }

    // A confirmed phone is the account key: it is changed by a code, never removed here, so every other way can go.
    [Theory]
    [InlineData(SignInWay.Passkey)]
    [InlineData(SignInWay.Telegram)]
    [InlineData(SignInWay.Google)]
    [InlineData(SignInWay.Facebook)]
    [InlineData(SignInWay.EmailAndPassword)]
    public void WithAConfirmedPhone_EveryOtherWayCanBeRemoved(SignInWay way)
    {
        var ways = new SignInWays(PhoneConfirmed: true, Passkeys: 1, Telegram: true, Google: true, Facebook: true, EmailAndPassword: true);

        Assert.True(ways.CanRemove(way));
    }

    [Fact]
    public void ThePhone_IsNeverRemoved()
    {
        var ways = new SignInWays(PhoneConfirmed: true, Passkeys: 1, Telegram: true, Google: true, Facebook: true, EmailAndPassword: true);

        Assert.False(ways.CanRemove(SignInWay.Phone));
    }

    // Removing what the person never had is not this guard's business — it must not claim «last way» for it.
    [Fact]
    public void AWayThePersonDoesNotHave_IsNotRefusedAsTheLastOne()
    {
        Assert.True((None with { Google = true }).CanRemove(SignInWay.Telegram));
    }

    [Fact]
    public void EnsureCanRemove_RefusesTheLastWay_WithTheDottedKey()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => (None with { Telegram = true }).EnsureCanRemove(SignInWay.Telegram));

        Assert.Equal("sign_in.last_way", ex.Message);
        Assert.Equal(SignInWays.LastWayKey, ex.Message);
    }

    [Fact]
    public void EnsureCanRemove_AllowsAWayBesideAnother()
    {
        (None with { Telegram = true, Google = true }).EnsureCanRemove(SignInWay.Telegram);
    }

    // DEC-432 / D52-X63j (#12166) — the way the account was born with is its key: never removed, whatever else stands beside it.
    [Fact]
    public void ThePrimaryWay_CannotBeRemoved_EvenBesideEveryOther()
    {
        var all = new SignInWays(PhoneConfirmed: true, Passkeys: 2, Telegram: true, Google: true, Facebook: true, EmailAndPassword: true, Primary: SignInWay.Telegram);

        Assert.False(all.CanRemove(SignInWay.Telegram));
        var ex = Assert.Throws<InvalidOperationException>(() => all.EnsureCanRemove(SignInWay.Telegram));
        Assert.Equal(SignInWays.PrimaryWayKey, ex.Message);
    }

    [Fact]
    public void AnotherWay_BesideThePrimary_CanBeRemoved()
    {
        var ways = None with { Telegram = true, Google = true, Primary = SignInWay.Telegram };

        Assert.True(ways.CanRemove(SignInWay.Google));
        ways.EnsureCanRemove(SignInWay.Google);
    }
}
