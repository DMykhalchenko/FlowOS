// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// #5408/DEC-126 — the one deliberate new path that may move FlowOSUser.UserName after account
// creation. Sibling to AccountPhoneConfirmationService, but actor-keyed rather than phone-keyed: see
// IAccountKeyPhoneChange for why.
public sealed class AccountKeyPhoneChangeService : IAccountKeyPhoneChange
{
    private readonly UserManager<FlowOSUser> _userManager;

    public AccountKeyPhoneChangeService(UserManager<FlowOSUser> userManager) => _userManager = userManager;

    public async Task<AccountKeyPhoneChangeResult> ChangeAsync(
        Guid actorId, AccountPhoneKey newPhone, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        if (user is null)
            return AccountKeyPhoneChangeResult.AccountNotFound;

        // Set on the tracked entity BEFORE SetUserNameAsync so its one persisting UpdateAsync call
        // writes both in a single SaveChanges — the same pairing ActorPhoneVerification uses for its
        // own PhoneNumber+PhoneNumberConfirmed pair.
        user.PhoneNumber = newPhone.Value;
        user.PhoneNumberConfirmed = true;

        // SetUserNameAsync, not a raw `UserName = ` assignment: it re-validates uniqueness (the
        // DuplicateUserName check below depends on this) and bumps the Identity security stamp, which
        // is what makes the caller's subsequent SignInManager.RefreshSignInAsync necessary and
        // sufficient — the same mechanism SetEmailAsync/ChangePasswordAsync already rely on.
        try
        {
            var result = await _userManager.SetUserNameAsync(user, newPhone.Value).ConfigureAwait(false);
            if (result.Succeeded)
                return AccountKeyPhoneChangeResult.Succeeded;

            return result.Errors.Any(e => e.Code == "DuplicateUserName")
                ? AccountKeyPhoneChangeResult.PhoneAlreadyTaken
                : AccountKeyPhoneChangeResult.Failed;
        }
        catch (DbUpdateException)
        {
            // Found in review, #5408: SetUserNameAsync's own uniqueness check-then-write is not
            // transactional. Two concurrent confirms for the same new number can both pass Identity's
            // pre-check before either commits; the SECOND SaveChanges then hits the real arbiter — the
            // unique index on NormalizedUserName — and this is that race resolving in the OTHER
            // request's favor, not a caller error.
            return AccountKeyPhoneChangeResult.PhoneAlreadyTaken;
        }
    }
}
