// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// The one place #5147 touches ASP.NET Core Identity directly — kept out of the Application layer for
// the same reason FlowOsUserClaimsPrincipalFactory lives here rather than there: UserManager is
// infrastructure, not something the application layer constructs.
public sealed class AccountPhoneConfirmationService : IAccountPhoneConfirmation
{
    private readonly UserManager<FlowOSUser> _userManager;
    public AccountPhoneConfirmationService(UserManager<FlowOSUser> userManager) => _userManager = userManager;

    public async Task<bool> ConfirmAsync(AccountPhoneKey phone, CancellationToken cancellationToken)
    {
        // #5135 — UserName carries the canonical phone (the account key), so this is the same lookup
        // sign-in itself already relies on: no second index, no separate phone→user query.
        var user = await _userManager.FindByNameAsync(phone.Value).ConfigureAwait(false);
        if (user is null)
            return false;

        // #5557 — asked BEFORE the write, not only by the callers afterwards. Every caller already asks
        // AccountPhoneConflictLookup again once this returns, but by then an unconditional flip here had
        // already MANUFACTURED the split those callers' own checks exist to refuse — the door failed
        // having already done the damage it was trying to avoid. Refusing the write here means a caller's
        // post-check finds the same split it would have, without this method having caused it.
        var conflict = await AccountPhoneConflictLookup
            .FindAsync(_userManager, phone, excluding: user.Id, cancellationToken)
            .ConfigureAwait(false);

        if (conflict is { Confirmed: true })
            return false;

        user.PhoneNumber = phone.Value;
        user.PhoneNumberConfirmed = true;

        try
        {
            var result = await _userManager.UpdateAsync(user).ConfigureAwait(false);
            return result.Succeeded;
        }
        catch (DbUpdateException ex) when (ConfirmedPhoneUniqueViolation.Is(ex))
        {
            return false;
        }
    }
}
