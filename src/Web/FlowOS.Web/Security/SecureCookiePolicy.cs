// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Security;

/// <summary>
/// Which <see cref="CookieSecurePolicy"/> the session and the antiforgery cookie carry (#9987, a DAST finding of #9892).
/// <see cref="CookieSecurePolicy.Always"/> everywhere the site is served over https — which is every deployed environment —
/// and <see cref="CookieSecurePolicy.SameAsRequest"/> only in the two environments reached over plain http on purpose:
/// Development (a LAN address) and the local Container (a published port). There a Secure cookie would never come back and
/// nobody could sign in. Behind the tunnel the app sees http unless forwarded headers say otherwise, so «same as the request»
/// is not a statement that the cookie is Secure; this one is.
/// </summary>
public static class SecureCookiePolicy
{
    public static CookieSecurePolicy For(IHostEnvironment environment) =>
        environment.IsDevelopment() || environment.IsEnvironment("Container")
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
}
