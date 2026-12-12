// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Account;

// #5976 / DEC-141 — the choke point. Every way this product signs a person in, and every refresh of a session,
// ends in SignInWithClaimsAsync: SignInAsync, PasswordSignInAsync, ExternalLoginSignInAsync and
// RefreshSignInAsync all funnel here. Refusing an operator-locked account HERE means no door — existing or
// future — can hand a locked person a session, whether or not its author remembered to ask.
//
// Identity's own lockout does NOT do this: SignInAsync never consults it (only the Password/External/TwoFactor
// paths do, through PreSignInCheck), and about nine doors here call SignInAsync directly after their own proof.
// So a lock that only set LockoutEnd would have stopped the password door and nothing else.
internal sealed class FlowOSSignInManager(
    UserManager<FlowOSUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<FlowOSUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<FlowOSUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<FlowOSUser> confirmation,
    IKnownDeviceSignInRecorder knownDevices)
    : SignInManager<FlowOSUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task SignInWithClaimsAsync(
        FlowOSUser user, AuthenticationProperties? authenticationProperties, IEnumerable<Claim> additionalClaims)
    {
        if (user.OperatorLockKind is { } kind)
            throw new OperatorLockedSignInException(kind, user.OperatorLockReason ?? string.Empty);

        await base.SignInWithClaimsAsync(user, authenticationProperties, additionalClaims).ConfigureAwait(false);

        // #12717 — after the session exists, so a refused or failed sign-in leaves no device behind.
        await knownDevices.RecordAsync(user, Context.RequestAborted).ConfigureAwait(false);
    }
}
