// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Security;

/// <summary>
/// The three environments FlowOS is served from over https — Production, Staging and Demo — and what that means for a cookie (#9987, a DAST finding
/// of #9892). There the session and the antiforgery cookie are <see cref="CookieSecurePolicy.Always"/>; everywhere else (a developer's machine, the
/// local container, the test hosts, which talk plain http on purpose) they stay <see cref="CookieSecurePolicy.SameAsRequest"/>, because a Secure cookie
/// would never come back over http and nobody could sign in. Behind the tunnel the app sees http unless something says otherwise, so «same as the
/// request» is not a statement that the cookie is Secure; this one is.
/// </summary>
public static class SecureCookiePolicy
{
    private static readonly string[] DeployedEnvironments = ["Production", "Staging", "Demo"];

    /// <summary>True for an environment that is only ever reached over https, through the tunnel.</summary>
    public static bool IsServedOverHttps(IHostEnvironment environment) =>
        DeployedEnvironments.Any(name => environment.IsEnvironment(name));

    public static CookieSecurePolicy For(IHostEnvironment environment) =>
        IsServedOverHttps(environment) ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
}
