// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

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

        user.PhoneNumber = phone.Value;
        user.PhoneNumberConfirmed = true;

        var result = await _userManager.UpdateAsync(user).ConfigureAwait(false);
        return result.Succeeded;
    }
}
