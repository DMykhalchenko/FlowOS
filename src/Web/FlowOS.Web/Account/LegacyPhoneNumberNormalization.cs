// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Web.Account;

/// <summary>
/// #5405 — brings every stored <c>PhoneNumber</c> to the one canonical form <see cref="AccountPhoneKey"/>
/// defines, once, at startup.
/// </summary>
/// <remarks>
/// Every write path in the product today assigns <c>phone.Value</c> off an <see cref="AccountPhoneKey"/>,
/// so nothing CREATES a non-canonical number any more. What remains is history: rows typed at
/// registration before #5135 made the phone the account key, which kept whatever the person typed —
/// two of them on production, in local Ukrainian form.
///
/// A row like that is not merely untidy. Every phone lookup in the product compares against the
/// canonical value, so such a row is invisible to all of them AT ONCE — including the #5401 guard added
/// specifically to stop a second account being created for a number somebody already holds. That guard
/// reads <c>u.PhoneNumber == phoneKey.Value</c> and quietly returns nothing for a row storing
/// <c>0XXXXXXXXX</c>, which is indistinguishable from "no such account" and lets the door create the
/// duplicate it was written to prevent.
///
/// So this runs as a startup fix rather than as SQL in a migration, deliberately: the completion rules
/// (which nine-digit strings become a Ukrainian mobile, which inputs are refused outright) live in
/// <see cref="AccountPhoneKey"/> and must not be transcribed into a second dialect where the two can
/// drift apart. Reusing the type is the whole point.
///
/// Idempotent: a row already canonical is not written. Deliberately conservative in two places —
/// a value <see cref="AccountPhoneKey.TryCreate"/> refuses is LEFT ALONE and logged rather than guessed
/// at, and a normalization that would land on a number another account already holds is skipped and
/// logged, because merging two accounts is a person's decision and not a startup task's.
/// </remarks>
internal static class LegacyPhoneNumberNormalization
{
    internal static async Task RunAsync(
        UserManager<FlowOSUser> userManager,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        // Every account carrying a number, decided in C# rather than filtered in SQL: "already
        // canonical" is AccountPhoneKey's judgement, and a SQL predicate approximating it would be the
        // second dialect this class exists to avoid. The set is every account with a phone, which is a
        // fraction of a user table and is read once per process start.
        var withPhone = await userManager.Users
            .Where(u => u.PhoneNumber != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var canonicalAlready = new HashSet<string>(
            withPhone.Select(u => u.PhoneNumber!).Where(p => AccountPhoneKey.TryCreate(p, out var k) && k.Value == p),
            StringComparer.Ordinal);

        foreach (var user in withPhone)
        {
            var stored = user.PhoneNumber!;

            if (!AccountPhoneKey.TryCreate(stored, out var canonical))
            {
                logger.LogWarning(
                    "Account {AccountId} stores a phone number that is not a valid account phone key; left "
                    + "unchanged for a person to resolve (#5405)",
                    user.Id);
                continue;
            }

            if (canonical.Value == stored)
                continue;

            if (canonicalAlready.Contains(canonical.Value))
            {
                logger.LogWarning(
                    "Account {AccountId} stores a non-canonical phone number whose canonical form is already "
                    + "held by another account; left unchanged rather than creating two accounts answering "
                    + "to one identifier (#5405)",
                    user.Id);
                continue;
            }

            // Assigned directly rather than through SetPhoneNumberAsync, which resets
            // PhoneNumberConfirmed — this is the SAME number written the same way, so the confirmation
            // that was already earned for it must survive.
            user.PhoneNumber = canonical.Value;

            var result = await userManager.UpdateAsync(user).ConfigureAwait(false);
            if (!result.Succeeded)
            {
                logger.LogError(
                    "Account {AccountId}: normalizing its stored phone number failed: {Errors} (#5405)",
                    user.Id,
                    string.Join("; ", result.Errors.Select(e => e.Description)));
                continue;
            }

            canonicalAlready.Add(canonical.Value);

            // The number itself is deliberately absent from this line: it is personal data, and the
            // account id is what an operator needs to follow it up.
            logger.LogInformation(
                "Account {AccountId}: stored phone number normalized to its canonical form (#5405)",
                user.Id);
        }
    }
}
