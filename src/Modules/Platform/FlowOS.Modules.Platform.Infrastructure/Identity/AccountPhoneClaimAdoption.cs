// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

public enum PhoneClaimAdoptionResult
{
    Adopted,
    NumberNotHeld,
    HeldElsewhere,
    Failed,
}

// DEC-365 (#7378) — the owner of an email-keyed account answered «Так, це я» to the letter about a number somebody proved by SMS: the number becomes THIS
// account's confirmed sign-in key (DEC-116/117), so the phone door resolves it from then on. The email, the password and everything else are untouched.
//
// The second deliberate path that moves UserName after account creation, and it earns that by needing TWO proofs, neither sufficient alone: receipt of the
// number by an SMS code at a door, and the owner of the account's EMAIL answering a single-use, 24-hour letter. It asks the canonical conflict lookup BEFORE
// writing, like every phone-identity write: since the letter went out, somebody may have registered the number (a different account KEYED by it) or confirmed it
// (the #5520 split) — then one number cannot also key this account, and nothing is written.
public static class AccountPhoneClaimAdoption
{
    public static async Task<PhoneClaimAdoptionResult> AdoptAsync(
        UserManager<FlowOSUser> users, FlowOSUser user, AccountPhoneKey phone, CancellationToken cancellationToken)
    {
        if (!user.HoldsPhone(phone))
            return PhoneClaimAdoptionResult.NumberNotHeld;

        var keyed = await users.FindByNameAsync(phone.Value).ConfigureAwait(false);
        if (keyed is not null && keyed.Id != user.Id)
            return PhoneClaimAdoptionResult.HeldElsewhere;

        var other = await AccountPhoneConflictLookup.FindAsync(users, phone, excluding: user.Id, cancellationToken).ConfigureAwait(false);
        if (other is { Confirmed: true })
            return PhoneClaimAdoptionResult.HeldElsewhere;

        // ONE UpdateAsync commits the key, the number and its confirmation together; it normalizes the new user name and runs the validators. The security
        // stamp is renewed, so every session that existed before the key moved ends.
        user.UserName = phone.Value;
        user.PhoneNumber = phone.Value;
        user.PhoneNumberConfirmed = true;
        user.EndAllSessions();

        try
        {
            return (await users.UpdateAsync(user).ConfigureAwait(false)).Succeeded
                ? PhoneClaimAdoptionResult.Adopted
                : PhoneClaimAdoptionResult.Failed;
        }
        catch (DbUpdateException)
        {
            // The unique index on NormalizedUserName is the real arbiter: another request took the number between the check and the write.
            return PhoneClaimAdoptionResult.HeldElsewhere;
        }
    }
}
