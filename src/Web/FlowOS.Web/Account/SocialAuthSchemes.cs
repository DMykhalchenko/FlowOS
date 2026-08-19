// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Authentication.Facebook;
using Microsoft.AspNetCore.Authentication.Google;

namespace FlowOS.Web.Account;

/// <summary>
/// The external-provider scheme names, in one place, aliased from the framework constants that
/// <c>AddSocialProviders</c>' own <c>.AddGoogle()</c>/<c>.AddFacebook()</c> register under — so these cannot
/// drift from what is actually registered, which a hand-written <c>"Google"</c> could.
///
/// Why this is not merely tidiness: <c>AuthenticationSchemeProvider</c> keys its dictionary with
/// <see cref="StringComparer.Ordinal"/>, so the lookup is CASE-SENSITIVE, and every one of these strings is
/// also compared against <c>UserLoginInfo.LoginProvider</c>. One stray <c>"google"</c> — a rename, a
/// lowercase-normalising refactor, a fourth provider copy-pasted off the wrong line — makes a correctly
/// configured deployment tell every user "Google linking is not available on this installation": a working
/// provider presented as absent, the exact inverse of #3842 and just as silent. No test would go red for it,
/// because the fixtures that exercise the guard supply no credentials either way.
/// </summary>
internal static class SocialAuthSchemes
{
    public const string Google = GoogleDefaults.AuthenticationScheme;

    public const string Facebook = FacebookDefaults.AuthenticationScheme;
}
