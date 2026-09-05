// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Domain;

// #5136. The three codes this module already had are minted while a person is signed in, so possession
// answers "which Telegram account is mine". This one is minted while NOBODY is signed in, so possession
// would answer "which browser gets the session" — and that is the claim these tests are about.
public sealed class TelegramSignInCodeTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);
    private const string Secret = "hash-of-the-minting-browsers-secret";
    private const long TelegramUser = 4242L;

    private static TelegramSignInCode Issued() => TelegramSignInCode.Issue("code-abc", Secret, Now);

    private static TelegramSignInCode Resolved()
    {
        var code = Issued();
        code.Resolve(TelegramUser, Now);
        return code;
    }

    [Fact]
    public void Consume_ReturnsTheTelegramAccountToResolveAnActorFrom()
    {
        var code = Resolved();

        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    // THE HIJACK, and the reason the session secret exists at all. An attacker who shows their own QR to
    // a victim ends up holding a code that resolved to the victim — every step of that genuine, no defect
    // anywhere. Possession of the code must therefore not be enough, and this is that assertion.
    //
    // Its control is the test above: the SAME resolved code, spent with the right secret, works. Without
    // that pairing this would pass just as well for a Consume that refuses everyone.
    [Fact]
    public void Consume_WithAnotherBrowsersSecret_IsRefused()
    {
        var code = Resolved();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume("hash-of-some-other-browser", Now));
        Assert.Equal("telegram.signin_code.wrong_session", ex.Message);
    }

    // A refused spend must not consume the code either — otherwise showing someone a QR and racing them
    // to the endpoint denies them their own sign-in, which is a cheaper attack than the hijack above.
    [Fact]
    public void Consume_RefusedForTheWrongSession_LeavesTheCodeSpendable()
    {
        var code = Resolved();

        Assert.Throws<InvalidOperationException>(() => code.Consume("hash-of-some-other-browser", Now));

        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    [Fact]
    public void Consume_BeforeTheBotHasAnswered_IsRefused()
    {
        var code = Issued();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Secret, Now));
        Assert.Equal("telegram.signin_code.not_resolved", ex.Message);
    }

    [Fact]
    public void Consume_ASecondTime_IsRefused()
    {
        var code = Resolved();
        code.Consume(Secret, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Secret, Now));
        Assert.Equal("telegram.signin_code.already_used", ex.Message);
    }

    // Telegram redelivers webhooks and a person can tap a link twice, so the aggregate refuses rather
    // than the caller — the same rule TelegramBindingAdoptionCode states for itself.
    [Fact]
    public void Resolve_ASecondTime_IsRefused()
    {
        var code = Resolved();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Resolve(TelegramUser, Now));
        Assert.Equal("telegram.signin_code.already_resolved", ex.Message);
    }

    [Fact]
    public void Resolve_AfterExpiry_IsRefused()
    {
        var code = Issued();

        var ex = Assert.Throws<InvalidOperationException>(
            () => code.Resolve(TelegramUser, code.ExpiresAtUtc.AddSeconds(1)));
        Assert.Equal("telegram.signin_code.expired", ex.Message);
    }

    [Fact]
    public void Consume_AfterExpiry_IsRefused()
    {
        var code = Resolved();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Secret, code.ExpiresAtUtc.AddSeconds(1)));
        Assert.Equal("telegram.signin_code.expired", ex.Message);
    }

    // The control for both expiry tests: the same code, one tick INSIDE its window, still works. Without
    // it "expired is refused" is green for a code that is never redeemable at all.
    [Fact]
    public void Consume_OneTickBeforeExpiry_StillWorks()
    {
        var code = Resolved();

        Assert.Equal(TelegramUser, code.Consume(Secret, code.ExpiresAtUtc));
    }

    [Fact]
    public void IsRedeemable_IsTrueOnlyWhileResolvedUnspentAndUnexpired()
    {
        var fresh = Issued();
        Assert.False(fresh.IsRedeemable(Now));

        var resolved = Resolved();
        Assert.True(resolved.IsRedeemable(Now));
        Assert.False(resolved.IsRedeemable(resolved.ExpiresAtUtc.AddSeconds(1)));

        resolved.Consume(Secret, Now);
        Assert.False(resolved.IsRedeemable(Now));
    }
}
