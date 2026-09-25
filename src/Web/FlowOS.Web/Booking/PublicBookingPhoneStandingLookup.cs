// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// <summary>
/// #6230 — the existence question the booking form asks on phone submit, BEFORE any code is sent.
/// flowos-ops#2085: the register door used to ask it only after <c>VerifyPhoneVerificationCodeCommand</c>
/// had spent the code, so a number held elsewhere burned a real code into a refusal the visitor could not
/// read. Asked by both the page (to choose the next step) and the door (which writes, and so must not trust
/// the page's answer).
/// </summary>
/// <remarks>
/// The same two lookups <c>AccountEndpoints.HandlePhoneDoorConfirm</c> makes, in the same order and with
/// the same Confirmed gate on the split: an unconfirmed second holder merely CLAIMED the number, and the
/// OTP outranks a claim for the keyed account's own sign-in.
/// </remarks>
public static class PublicBookingPhoneStandingLookup
{
    public static async Task<PublicBookingPhoneStanding> ResolveAsync(
        UserManager<FlowOSUser> userManager, AccountPhoneKey phoneKey, CancellationToken cancellationToken)
    {
        var keyed = await userManager.FindByNameAsync(phoneKey.Value);
        if (keyed is not null)
        {
            var split = await AccountPhoneConflictLookup
                .FindAsync(userManager, phoneKey, excluding: keyed.Id, cancellationToken)
                .ConfigureAwait(false);

            return split is { Confirmed: true }
                ? PublicBookingPhoneStanding.SplitAcrossAccounts
                : PublicBookingPhoneStanding.SignIn;
        }

        var holder = await AccountPhoneConflictLookup
            .FindAsync(userManager, phoneKey, excluding: null, cancellationToken)
            .ConfigureAwait(false);

        return holder is null ? PublicBookingPhoneStanding.NoAccount : PublicBookingPhoneStanding.HeldElsewhere;
    }

    /// <summary>The error code a refusing standing redirects/renders with; <c>null</c> for the two that proceed.</summary>
    public static string? RefusalCode(PublicBookingPhoneStanding standing) => standing switch
    {
        PublicBookingPhoneStanding.HeldElsewhere => "phone_held_by_another_sign_in",
        PublicBookingPhoneStanding.SplitAcrossAccounts => "phone_split_across_accounts",
        _ => null,
    };
}
