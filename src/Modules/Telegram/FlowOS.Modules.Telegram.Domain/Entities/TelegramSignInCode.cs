// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Telegram.Domain.Entities;

// #5136 — the door a person walks IN through, and the fourth code in this module rather than a reuse of
// any of the three that exist. The difference is not the direction the code travels; it is who is
// authenticated when it is minted.
//
//   TelegramLinkCode (#4514)          web issues, bot consumes — a signed-in person in the browser
//   TelegramBindingAdoptionCode       bot issues, web consumes — a signed-in person in the browser
//   PlatformTelegramBinding.Code      web issues, bot consumes — a signed-in person in the browser
//   THIS ONE                          web issues, bot consumes — NOBODY in the browser
//
// All three existing codes are minted while the person is known, so possession says "this Telegram
// account is mine". Here nobody is signed in, so possession would say "this BROWSER gets the session" —
// which is a different and far more dangerous claim.
//
// WHY POSSESSION ALONE CANNOT BE THE CLAIM. The QR sign-in hijack needs no defect to work: an attacker
// opens the sign-in page, gets their own code, shows that QR to a victim (a lookalike page, a forwarded
// image), the victim scans it and presses Start at the REAL bot — every step genuine — and the code
// resolves to the victim while the attacker is the one holding it. CSPRNG, a short lifetime and
// single-use do not close this: all three defend against GUESSING the code, and here it is not guessed,
// it is shown away voluntarily. So the code is bound to the browser session that minted it — a secret
// set as a cookie at issue time, its hash stored here, and BOTH halves required to consume. The
// attacker then has a code with no cookie, and the victim a cookie whose browser minted no code.
//
// WHY IT STORES NO ACTOR. Two reasons that agree. IPlatformGlobal forbids a PlatformActorId outright
// (PlatformGlobalScopeTests), and an actor here would be a nullable-actor row waiting to be filled in —
// exactly the shape PlatformTelegramBinding's own comment gives for why IPlatformOwned did NOT fit it.
// So this records the TELEGRAM ACCOUNT that started it, and the actor is resolved at consume time from
// the active PlatformTelegramBinding — the same natural key, and the same reasoning,
// TelegramBindingAdoptionCode already states for itself.
public sealed class TelegramSignInCode : IPlatformGlobal
{
    /// <summary>Every sign-in code carries this prefix in the deep link, and it is not decoration.</summary>
    /// <remarks>
    /// The platform webhook dispatches to the FIRST handler whose <c>CanHandle</c> claims an update and
    /// then returns (<c>PlatformTelegramWebhookProcessor</c>). The verification handler claims ANY
    /// <c>/start &lt;code&gt;</c>, so without a way to tell the two kinds apart, which handler gets a code
    /// would be decided by REGISTRATION ORDER — and the loser's codes would be answered «це посилання
    /// більше не діє», a wrong answer that looks like an expired link rather than like a misroute.
    ///
    /// Registration order is exactly the wrong thing to depend on: it is invisible at the point where it
    /// breaks, and nothing near either handler would say why. The prefix makes the boundary explicit and
    /// order-independent — each handler claims its own shape and neither can take the other's.
    /// </remarks>
    public const string DeepLinkPrefix = "si_";

    public Guid Id { get; private set; }

    /// <summary>Carried in the deep link (<c>t.me/&lt;bot&gt;?start=&lt;code&gt;</c>) and therefore visible
    /// to anyone the link is shown to — which is why it is only ever HALF the claim.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Hash of the secret handed to the minting browser. The other half, and the half an
    /// attacker who merely displays the QR can never hold.</summary>
    public string SessionSecretHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }

    /// <summary>Which Telegram account pressed Start — written by <see cref="Claim"/>, which knows this
    /// and nothing about the browser. Not an actor: see the type comment.</summary>
    /// <remarks>
    /// NO CHAT ID HERE, and the omission is deliberate — the module's other platform-scoped aggregate,
    /// <see cref="PlatformTelegramBinding"/>, carries one because "a bot that cannot answer is
    /// indistinguishable from a broken one" (#4788), so its absence here reads as a forgotten field
    /// until someone says otherwise.
    ///
    /// This row is spent within its lifetime and never speaks to anyone: the webhook that writes it
    /// already holds the chat id from the update it is handling, and anything that must ANSWER the
    /// person — the contact request on the registration branch, any later message — goes through the
    /// binding, which stores it for exactly that reason. Copying it here would be a second, staler
    /// place to look up the same chat.
    /// </remarks>
    public long? ClaimedTelegramUserId { get; private set; }

    public DateTimeOffset? ClaimedAtUtc { get; private set; }

    public DateTimeOffset? ResolvedAtUtc { get; private set; }
    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    public bool IsResolved => ResolvedAtUtc is not null;

    public bool IsRedeemable(DateTimeOffset now) =>
        IsResolved && ConsumedAtUtc is null && now <= ExpiresAtUtc;

    /// <summary>#5304 — what the waiting browser is told, and the only read that may answer it.</summary>
    /// <remarks>
    /// The session hash is required here even though nothing is spent, because a poll that answered
    /// without it would be a way to watch someone else's code resolve — the same claim
    /// <see cref="Consume"/> refuses, asked in the present tense. A caller that does not hold the secret
    /// gets <see cref="TelegramSignInProgress.Dead"/>, indistinguishable from an expired or unknown code:
    /// see that enum for why the four failing states are one answer.
    /// </remarks>
    public TelegramSignInProgress ProgressFor(string sessionSecretHash, DateTimeOffset now)
    {
        if (!MatchesSession(sessionSecretHash) || ConsumedAtUtc is not null || now > ExpiresAtUtc)
            return TelegramSignInProgress.Dead;

        return ResolvedAtUtc is null ? TelegramSignInProgress.Waiting : TelegramSignInProgress.Ready;
    }

    /// <summary>#5138 — whether resolving this code also CREATED the account it signs into, as opposed
    /// to an ordinary sign-in for someone already registered. Not derivable from anything else on this
    /// row: a registration and a sign-in resolve through two different call sites
    /// (<see cref="TelegramSignInHandler"/>'s SIGN-IN branch vs. the registration flow that completes on
    /// the shared contact), and nothing about the row itself — same fields, same shape — tells them
    /// apart afterward. The browser's completion endpoint reads this to decide whether to route a fresh
    /// account into the backup-authenticator nudge instead of straight into the feed.</summary>
    public bool IsNewAccountRegistration { get; private set; }

    /// <summary>Records that this resolution was a registration. Separate from <see cref="Resolve"/>
    /// rather than a parameter on it: every existing caller of <c>Resolve</c> is an ordinary sign-in, and
    /// changing that signature would force each of them to state a fact that isn't theirs. Only the one
    /// caller that actually created an account calls this, right after resolving.</summary>
    public void MarkAsNewAccountRegistration()
    {
        if (ResolvedAtUtc is null)
            throw new InvalidOperationException("telegram.signin_code.not_resolved");

        IsNewAccountRegistration = true;
    }

    private TelegramSignInCode() { }

    public static TelegramSignInCode Issue(string code, string sessionSecretHash, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionSecretHash);

        return new TelegramSignInCode
        {
            Id = Guid.NewGuid(),
            Code = code,
            SessionSecretHash = sessionSecretHash,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(TelegramLinkCode.Lifetime),
        };
    }

    /// <summary>Records WHO followed the deep link, without making the code spendable. Idempotent for
    /// that same Telegram account, refused for any other.</summary>
    /// <remarks>
    /// SPLIT FROM <see cref="Resolve"/> because the two branches of the door need them at different
    /// moments, and collapsing them was only correct for one of the two.
    ///
    /// Signing IN, both happen at once: the person is already bound, so the moment we know who followed
    /// the link we also know who to sign in.
    ///
    /// REGISTERING, they cannot. There is no account yet, and the number that will become its key
    /// arrives in a SEPARATE update — the shared contact. Making the code spendable at `/start` would
    /// open a window in which a waiting browser is sent to sign in to an account that does not exist;
    /// worse, the contact may never arrive at all (a person presses Start and shares nothing), and then
    /// a spendable code with no account behind it would last until it expired. So `/start` only claims,
    /// and the contact resolves.
    ///
    /// A REDELIVERED WEBHOOK IS NOT A SECOND TAP — it is the same tap arriving twice, which Telegram
    /// does whenever our acknowledgement did not get back to it. Treating it as a conflict produced a
    /// contradiction the person could read: «Готово» from the first delivery, «це посилання більше не
    /// діє» from the second, for one action taken once (caught in review by Tesseract). WHO separates
    /// the two cases: the same account is a redelivery and is silent; a DIFFERENT one on a claimed code
    /// is a real collision — two Telegram accounts answering one browser — and refuses without moving
    /// the answer already recorded.
    /// </remarks>
    public void Claim(long telegramUserId, DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.signin_code.already_used");

        if (ClaimedTelegramUserId is { } already)
        {
            if (already == telegramUserId)
                return;

            throw new InvalidOperationException("telegram.signin_code.claimed_by_another");
        }

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.signin_code.expired");

        ClaimedTelegramUserId = telegramUserId;
        ClaimedAtUtc = now;
    }

    /// <summary>Makes a claimed code spendable — the browser may now exchange it for a session.
    /// Idempotent, for the same reason <see cref="Claim"/> is.</summary>
    public void Resolve(DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.signin_code.already_used");

        if (ClaimedTelegramUserId is null)
            throw new InvalidOperationException("telegram.signin_code.not_claimed");

        if (ResolvedAtUtc is not null)
            return;

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.signin_code.expired");

        ResolvedAtUtc = now;
    }

    /// <summary>Spend it, exactly once, and only for the browser that minted it. Returns the Telegram
    /// account to resolve an actor from — never an actor itself.</summary>
    /// <remarks>
    /// The secret is compared in fixed time. A byte-by-byte comparison here would leak how much of a
    /// guess is correct to whoever can time the endpoint, which turns the second half of the claim back
    /// into something brute-forceable — and the whole point of that half is that possession of the code
    /// must not be enough.
    /// </remarks>
    public long Consume(string sessionSecretHash, DateTimeOffset now)
    {
        if (ConsumedAtUtc is not null)
            throw new InvalidOperationException("telegram.signin_code.already_used");

        if (ResolvedAtUtc is null || ClaimedTelegramUserId is not { } telegramUserId)
            throw new InvalidOperationException("telegram.signin_code.not_resolved");

        if (now > ExpiresAtUtc)
            throw new InvalidOperationException("telegram.signin_code.expired");

        if (!MatchesSession(sessionSecretHash))
            throw new InvalidOperationException("telegram.signin_code.wrong_session");

        ConsumedAtUtc = now;
        return telegramUserId;
    }

    private bool MatchesSession(string candidateHash) =>
        !string.IsNullOrEmpty(candidateHash)
        && CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(SessionSecretHash),
            Encoding.UTF8.GetBytes(candidateHash));
}
