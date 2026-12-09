// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OAuth.Claims;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

// #12175 — Google's userinfo says whether it vouches for the address (email_verified); the stock claim actions drop that
// field, so the callbacks would trust an address Google itself does not. The value is kept as its own claim and read
// back here, so the rule has one home.
public static class ExternalLoginClaims
{
    public const string GoogleEmailVerified = "urn:flowos:google:email_verified";

    private const string GoogleEmailVerifiedJsonKey = "email_verified";

    public static void MapGoogleEmailVerified(ClaimActionCollection claimActions)
        => claimActions.MapJsonKey(GoogleEmailVerified, GoogleEmailVerifiedJsonKey);

    // A missing claim is not verified: the provider said nothing, so nothing vouches for the address.
    public static bool IsGoogleEmailVerified(ClaimsPrincipal principal)
        => bool.TryParse(principal.FindFirstValue(GoogleEmailVerified), out var verified) && verified;
}
