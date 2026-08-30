// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// #4787 — answers "has this account's email been confirmed", read fresh via UserManager rather than a
/// claim: the auth cookie is not refreshed when confirm-email runs, so a claim baked in at sign-in would
/// still read unconfirmed for the rest of that session even after the person confirms in another tab.
///
/// <para>Wraps <see cref="UserManager{TUser}"/> behind a narrow lookup for the same reason as
/// <see cref="UsableMembershipLookup"/> and <see cref="FlowOS.Web.Booking.TrialEligibilityLookup"/>:
/// Booking must not reference Platform/Auth, so the host composes them, and a test exercising the
/// self-service booking paths can fake this one small method instead of standing up Identity's
/// <c>UserManager</c>.</para>
public sealed class ActorEmailConfirmationLookup
{
    private readonly UserManager<FlowOSUser> _userManager;

    public ActorEmailConfirmationLookup(UserManager<FlowOSUser> userManager)
    {
        _userManager = userManager;
    }

    /// <summary>True when the account is confirmed; false for an unconfirmed OR missing account — a
    /// missing account can never book, so it is refused the same way an unconfirmed one is.</summary>
    public async Task<bool> IsConfirmedAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        return user?.EmailConfirmed ?? false;
    }
}
