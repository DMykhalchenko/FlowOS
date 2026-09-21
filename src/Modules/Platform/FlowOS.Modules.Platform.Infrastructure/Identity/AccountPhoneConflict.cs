// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

/// <summary>The account already holding a number that a door is about to key a NEW account by.</summary>
public sealed record AccountPhoneConflict(Guid AccountId, bool Confirmed);

/// <summary>
/// #5403 — the one definition of "somebody already holds this number", shared by every door that can
/// create a phone-keyed account, and — since #5520 — by the sign-in path that resolves an EXISTING
/// one. Both need the same question; only the account to exclude differs.
/// </summary>
/// <remarks>
/// Both doors need the same question answered and were answering it separately, which is how they came
/// to disagree: the Telegram door gained this check in #5401 and the phone/OTP door never had it, so
/// the identical defect stayed open at the second door while the first was reported fixed.
///
/// The lookup a door performs FIRST — <c>FindByNameAsync(phoneKey)</c> — sees only accounts KEYED by
/// the number, which since #5135 means <c>UserName</c>. An account created before that keeps an
/// email-shaped UserName while still holding the number in <c>PhoneNumber</c>, so it is invisible
/// there while holding the very number the door has just proved. Creating a second account for it is
/// worse than refusing: the person lands in an empty account while their real one still answers to the
/// same number, and NOTHING reports it — there was no unique constraint on PhoneNumber (#5135 relies on
/// Identity's NormalizedUserName index instead), and from the browser the door simply succeeds. Since
/// #5991 a CONFIRMED number has one — <c>ux_aspnetusers_confirmed_phone</c> — so a race past this lookup
/// is refused by the database, and a merely claimed one still is not, which is why this lookup stays.
///
/// Compared CANONICALLY, not by the stored spelling, which is the correction #5405 forced. Asking
/// <c>PhoneNumber == key.Value</c> answers a narrower question than it appears to — it finds accounts
/// whose number is stored in the canonical spelling — and two production rows were stored in local
/// form, so the #5401 guard silently did not protect the two accounts it most needed to. A miss there
/// is indistinguishable from "nobody holds this number".
///
/// Deliberately NOT narrowed to <c>PhoneNumberConfirmed</c>. Confirmed means the number is proven to be
/// that account's; unconfirmed means it is merely claimed — but in neither case is "create a second
/// account answering to the same identifier" right, because DEC-116/DEC-117 make the phone the
/// IDENTIFIER, and an ambiguous identifier is resolved by a person. Measured on prod 2026-09-08: every
/// account that could be protected here had <c>PhoneNumberConfirmed = false</c>, so a confirmed-only
/// guard fires on nothing at all — that was #5400's first version, shipped green and inert.
/// </remarks>
public static class AccountPhoneConflictLookup
{
    /// <param name="excluding">
    /// An account to leave out of the answer. The create path passes none — no account is keyed by the
    /// number yet, so every match is somebody else. The SIGN-IN path passes the phone-keyed account it
    /// just resolved, because that account holds the number too and would otherwise match itself,
    /// turning "somebody else also holds this" into "always yes" (#5520).
    /// </param>
    public static async Task<AccountPhoneConflict?> FindAsync(
        UserManager<FlowOSUser> userManager,
        AccountPhoneKey phoneKey,
        Guid? excluding,
        CancellationToken cancellationToken)
    {
        // A SQL `IN` over the spellings that canonicalize to this key, rather than one equality on the
        // canonical spelling. The set is derived by AccountPhoneKey from its own completion rules, so
        // the two cannot drift apart.
        var forms = phoneKey.EquivalentStoredForms();

        var match = await userManager.Users
            .Where(u => u.PhoneNumber != null && forms.Contains(u.PhoneNumber))
            .Where(u => excluding == null || u.Id != excluding)
            // A CONFIRMED holder first, then by Id.
            //
            // The Id tiebreak is what makes the answer REPRODUCIBLE. Three accounts can hold one number
            // (ConfirmAsync overwrites PhoneNumber with whatever Telegram vouched, with no uniqueness
            // check), and an unordered FirstOrDefault would let two doors name two different accounts for
            // the same split — in the very log line a merge is driven from.
            //
            // Confirmed-first is what makes it ANSWER the question its callers ask (#5552). Every guard
            // built on this lookup reads `is { Confirmed: true }`, so with an Id-only order a merely
            // CLAIMED holder that happened to sort first masked a PROVED one that sorted later, and the
            // guard passed on the strength of the account it did not need to know about. One row masking
            // another is invisible from the call site: the lookup answered honestly about the account it
            // named, and named the wrong one. Deliberately not narrowed to confirmed holders instead —
            // the create-path callers need the claimed ones too (see the remarks above).
            .OrderByDescending(u => u.PhoneNumberConfirmed)
            .ThenBy(u => u.Id)
            .Select(u => new { u.Id, u.PhoneNumberConfirmed })
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        return match is null ? null : new AccountPhoneConflict(match.Id, match.PhoneNumberConfirmed);
    }
}
