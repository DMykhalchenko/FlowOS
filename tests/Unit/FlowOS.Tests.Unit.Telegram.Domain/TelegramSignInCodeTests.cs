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

    // Signing IN: both steps at the same moment, because the person is already bound.
    private static TelegramSignInCode Resolved()
    {
        var code = Issued();
        code.Claim(TelegramUser, Now);
        code.Resolve(Now);
        return code;
    }

    // REGISTERING: claimed at /start, and not resolvable until the contact arrives in a separate update.
    private static TelegramSignInCode ClaimedOnly()
    {
        var code = Issued();
        code.Claim(TelegramUser, Now);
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

    // A REDELIVERED WEBHOOK IS NOT A SECOND TAP. Telegram redelivers whenever our acknowledgement did
    // not reach it, so the same tap arrives twice — and refusing it produced a contradiction the person
    // could read: «Готово», then «це посилання більше не діє», for one action taken once.
    [Fact]
    public void Claim_RedeliveredForTheSameTelegramAccount_IsIdempotent()
    {
        var code = Resolved();

        code.Claim(TelegramUser, Now);

        Assert.True(code.IsResolved);
        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    // The other half, and the reason idempotence is scoped to WHO rather than granted outright: two
    // Telegram accounts answering one browser's code is a real collision, and silently overwriting who
    // is about to be signed in would be the worst possible reading of "be forgiving about repeats".
    [Fact]
    public void Claim_ByADifferentTelegramAccount_IsRefused()
    {
        var code = Resolved();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Claim(TelegramUser + 1, Now));
        Assert.Equal("telegram.signin_code.claimed_by_another", ex.Message);
    }

    // And the collision must not move the answer either — a refusal that had already overwritten the
    // account would be a refusal in message only.
    [Fact]
    public void Claim_ByADifferentTelegramAccount_LeavesTheFirstAnswerStanding()
    {
        var code = Resolved();

        Assert.Throws<InvalidOperationException>(() => code.Claim(TelegramUser + 1, Now));

        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    [Fact]
    public void Claim_AfterExpiry_IsRefused()
    {
        var code = Issued();

        var ex = Assert.Throws<InvalidOperationException>(
            () => code.Claim(TelegramUser, code.ExpiresAtUtc.AddSeconds(1)));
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

        Assert.False(ClaimedOnly().IsRedeemable(Now));

        var resolved = Resolved();
        Assert.True(resolved.IsRedeemable(Now));
        Assert.False(resolved.IsRedeemable(resolved.ExpiresAtUtc.AddSeconds(1)));

        resolved.Consume(Secret, Now);
        Assert.False(resolved.IsRedeemable(Now));
    }

    // #5304 — what the WAITING BROWSER is told, which is a different question from IsRedeemable: the
    // browser is asking whether to keep waiting, and "no" splits into two answers it must act on
    // differently. The registration window is the case that makes the split real — claimed but not
    // resolved is emphatically not dead, and a page that read it as dead would give up on a person who
    // is still in the middle of sharing their contact.
    [Fact]
    public void ProgressFor_TellsWaitingApartFromDead()
    {
        Assert.Equal(TelegramSignInProgress.Waiting, Issued().ProgressFor(Secret, Now));
        Assert.Equal(TelegramSignInProgress.Waiting, ClaimedOnly().ProgressFor(Secret, Now));

        var resolved = Resolved();
        Assert.Equal(TelegramSignInProgress.Ready, resolved.ProgressFor(Secret, Now));
        Assert.Equal(TelegramSignInProgress.Dead, resolved.ProgressFor(Secret, resolved.ExpiresAtUtc.AddSeconds(1)));

        resolved.Consume(Secret, Now);
        Assert.Equal(TelegramSignInProgress.Dead, resolved.ProgressFor(Secret, Now));
    }

    // The reason the poll can be anonymous. Possession of the code is half a claim here as everywhere
    // else in this aggregate, so watching someone else's code resolve is refused in exactly the shape
    // Consume refuses spending it — and the refusal is INDISTINGUISHABLE from an expired code, which is
    // what stops the poll from being an oracle for whether a code was ever real.
    [Fact]
    public void ProgressFor_WithoutTheMintingBrowsersSecret_IsDead_EvenOnceResolved()
    {
        var code = Resolved();

        Assert.Equal(TelegramSignInProgress.Ready, code.ProgressFor(Secret, Now));
        Assert.Equal(TelegramSignInProgress.Dead, code.ProgressFor("some-other-browsers-hash", Now));
        Assert.Equal(TelegramSignInProgress.Dead, code.ProgressFor(string.Empty, Now));
    }

    // THE REGISTRATION WINDOW, and the whole reason Claim and Resolve are two steps. Between /start and
    // the shared contact there is no account yet, so the code must NOT be spendable — a browser waiting
    // on the page would otherwise be sent to sign in to something that does not exist.
    [Fact]
    public void Consume_WhenOnlyClaimed_IsRefused()
    {
        var code = ClaimedOnly();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Consume(Secret, Now));
        Assert.Equal("telegram.signin_code.not_resolved", ex.Message);
    }

    // Its control: the SAME code, once the contact has resolved it, spends normally. Without this the
    // test above is green for a code that can never be spent at all.
    [Fact]
    public void Consume_AfterTheContactResolvesIt_Works()
    {
        var code = ClaimedOnly();

        code.Resolve(Now);

        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    // Resolving what nobody claimed would mean a code becoming spendable with no Telegram account behind
    // it — a session issued to whoever holds the string.
    [Fact]
    public void Resolve_WithoutAClaim_IsRefused()
    {
        var code = Issued();

        var ex = Assert.Throws<InvalidOperationException>(() => code.Resolve(Now));
        Assert.Equal("telegram.signin_code.not_claimed", ex.Message);
    }

    // Telegram redelivers the CONTACT update too, not only /start.
    [Fact]
    public void Resolve_Redelivered_IsIdempotent()
    {
        var code = ClaimedOnly();

        code.Resolve(Now);
        code.Resolve(Now);

        Assert.Equal(TelegramUser, code.Consume(Secret, Now));
    }

    // #5138 — the flag the browser's completion endpoint reads to route a fresh account into the
    // backup-authenticator nudge instead of straight to the feed. Defaults false: an ordinary sign-in
    // (the Resolved() helper, used by nearly every test above) must never look like a registration.
    [Fact]
    public void IsNewAccountRegistration_DefaultsFalse()
    {
        Assert.False(Resolved().IsNewAccountRegistration);
    }

    [Fact]
    public void MarkAsNewAccountRegistration_SetsTheFlag()
    {
        var code = ClaimedOnly();
        code.Resolve(Now);

        code.MarkAsNewAccountRegistration();

        Assert.True(code.IsNewAccountRegistration);
    }

    // Mirrors Resolve's own rule: marking a fact about a resolution before the resolution happened would
    // be recording something that has not occurred yet.
    [Fact]
    public void MarkAsNewAccountRegistration_BeforeResolve_IsRefused()
    {
        var code = ClaimedOnly();

        var ex = Assert.Throws<InvalidOperationException>(code.MarkAsNewAccountRegistration);
        Assert.Equal("telegram.signin_code.not_resolved", ex.Message);
    }

    // The flag survives the spend that follows it — Consume only stamps ConsumedAtUtc, and the
    // completion endpoint reads IsNewAccountRegistration on the same row right after consuming.
    [Fact]
    public void MarkAsNewAccountRegistration_SurvivesConsume()
    {
        var code = ClaimedOnly();
        code.Resolve(Now);
        code.MarkAsNewAccountRegistration();

        code.Consume(Secret, Now);

        Assert.True(code.IsNewAccountRegistration);
    }
}
