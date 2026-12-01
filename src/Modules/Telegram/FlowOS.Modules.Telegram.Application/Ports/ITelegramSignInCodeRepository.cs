// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Modules.Telegram.Application.Ports;

/// #5136 — the sign-in door's codes. Like <see cref="IPlatformTelegramBindingRepository"/> every method
/// here is deliberately without a <c>TenantId</c>, and unlike it, also without an actor: at issue time
/// nobody is signed in, which is the whole reason this code exists separately from the other three.
///
/// <para>Deliberately narrow, and the rule is stated precisely rather than broadly, because a broad
/// version of it would have been wrong within the hour. What must never exist is a lookup BY THE
/// SESSION SECRET: the secret is half the claim and is checked by the aggregate, so a query that found
/// a row by it would be a way to skip that check. Nothing else about narrowness is load-bearing.</para>
///
/// <para>The first version of this comment said "no list by actor, no find-the-newest-for-this-Telegram-
/// user, no bulk read — every extra way to reach a row is another way to reach someone else's row",
/// which reads as a ban on lookups in general. The registration branch then needed exactly one of
/// them, for a reason that does not weaken anything: between `/start` and the shared contact the code
/// is CLAIMED but not resolved, and the contact update carries no code — only the Telegram account. A
/// rule with an unstated exception stops being a rule, so the rule is corrected here rather than
/// quietly excepted.</para>
public interface ITelegramSignInCodeRepository
{
    Task AddAsync(TelegramSignInCode code, CancellationToken cancellationToken);

    /// <summary>The row a deep link or a returning browser names. Null when the code is unknown —
    /// which a caller must treat exactly like an expired or spent one, and never distinguish out loud:
    /// telling an unknown code apart from a known one turns this into an oracle for guessing codes.
    /// </summary>
    Task<TelegramSignInCode?> FindByCodeAsync(string code, CancellationToken cancellationToken);

    /// <summary>The code this Telegram account claimed at `/start` and has not yet resolved — the row
    /// the shared-contact update belongs to, which carries no code of its own.</summary>
    /// <remarks>
    /// Scoped to CLAIMED-AND-UNRESOLVED on purpose: a resolved code is already the browser's to spend,
    /// and a consumed one is finished, so neither is something a later contact should be able to reach.
    /// Returning the most recent claim, because a person may abandon one attempt and start another, and
    /// the newest is the one they are actually standing in.
    /// </remarks>
    Task<TelegramSignInCode?> FindClaimedUnresolvedAsync(long telegramUserId, CancellationToken cancellationToken);

    /// <summary>How many sign-in codes were minted in the window — a count, for the platform home's weekly numbers (#7553). The
    /// rows are IPlatformGlobal: a code belongs to a browser session, not to a studio.</summary>
    Task<int> CountIssuedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
