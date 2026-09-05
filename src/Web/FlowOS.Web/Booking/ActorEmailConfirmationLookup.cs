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

    /// <summary>True when the account is confirmed OR HAS NO EMAIL AT ALL; false for an account with an
    /// unconfirmed email, and for a missing account — a missing account can never book, so it is refused
    /// the same way an unconfirmed one is.</summary>
    /// <remarks>
    /// #5135 — the email became optional when the phone became the account key (DEC-116/DEC-117). An
    /// account with no email has <c>EmailConfirmed == false</c> forever, because there is nothing to
    /// confirm, so the old reading refused it every time and no action the person could take would
    /// change that: they would be permanently unable to book, with the product telling them to confirm
    /// an address they never gave. Absence is not the same answer as "given and unproven", and this is
    /// the line that has to tell them apart.
    ///
    /// This does not drop the guarantee the gate exists for — that a booking reaches a real contact
    /// channel. For such an account the channel is the phone, and <see cref="ActorPhoneConfirmationLookup"/>
    /// is the gate that carries it; the caller already consults both.
    /// </remarks>
    public async Task<bool> IsConfirmedAsync(Guid actorId, CancellationToken cancellationToken)
    {
        var user = await _userManager.FindByIdAsync(actorId.ToString()).ConfigureAwait(false);
        if (user is null)
            return false;

        return string.IsNullOrWhiteSpace(user.Email) || user.EmailConfirmed;
    }
}
