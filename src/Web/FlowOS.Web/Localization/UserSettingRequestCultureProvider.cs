// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Microsoft.AspNetCore.Localization;

namespace FlowOS.Web.Localization;

/// <summary>
/// Highest-priority culture provider: an authenticated user's explicitly chosen language, carried as
/// a <see cref="CultureClaim"/> claim. This is the extension point for the persisted per-user setting
/// (#1015) — until that lands, the claim is simply absent and resolution falls through to the cookie,
/// then <c>Accept-Language</c>, then the default. Unknown/unsupported claim values are ignored so they
/// cannot pin the UI to a culture the app does not ship.
/// </summary>
internal sealed class UserSettingRequestCultureProvider : RequestCultureProvider
{
    public const string CultureClaim = "culture";

    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        var culture = httpContext.User.FindFirstValue(CultureClaim);
        if (string.IsNullOrWhiteSpace(culture) || !SupportedCultures.Codes.Contains(culture))
            return Task.FromResult<ProviderCultureResult?>(null);

        return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(culture));
    }
}
