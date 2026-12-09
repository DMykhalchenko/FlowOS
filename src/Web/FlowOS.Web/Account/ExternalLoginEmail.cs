// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

// #12175 — the address a provider's completed login lets a callback act on: link an account by it, or make it a new
// account's key. Google vouches only for an address it marks verified (an unverified one is no address, google_no_email);
// Facebook returns only confirmed addresses (DEC-432), so its claim is taken as it comes.
internal static class ExternalLoginEmail
{
    public static string? Trusted(ExternalLoginInfo info)
        => info.LoginProvider == SocialAuthSchemes.Google && !ExternalLoginClaims.IsGoogleEmailVerified(info.Principal)
            ? null
            : info.Principal.FindFirstValue(ClaimTypes.Email);
}
