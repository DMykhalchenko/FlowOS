// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Localization;

/// <summary>
/// Endpoint behind the language switcher. A server POST (not JS) so the culture is set authoritatively
/// server-side — cookie for everyone, plus the persisted <see cref="UserSettingRequestCultureProvider.CultureClaim"/>
/// claim for an authenticated user — and the redirect reloads the page so it re-renders in the new
/// culture. The full reload also sidesteps the Blazor Server circuit-culture limitation: each switch is
/// a fresh request where RequestLocalization re-resolves the culture.
/// </summary>
internal static class CultureEndpoints
{
    public static WebApplication MapCultureEndpoints(this WebApplication app)
    {
        app.MapPost("/culture/set", HandleSetCulture)
           .AllowAnonymous()
           .DisableAntiforgery();
        return app;
    }

    private static async Task<IResult> HandleSetCulture(
        HttpContext context,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        [FromForm] string culture,
        [FromForm] string? returnUrl)
    {
        var resolved = ResolveCulture(culture);

        context.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(resolved)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true });

        // Authenticated: persist the choice as a user claim so it wins on every future request/session
        // (UserSettingRequestCultureProvider reads it). RefreshSignInAsync rebuilds the auth cookie so
        // the new claim takes effect without a re-login.
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var user = await userManager.GetUserAsync(context.User);
            if (user is not null)
            {
                // Atomic single-claim swap — never a window with the claim removed but not yet re-added.
                var cultureClaim = new Claim(UserSettingRequestCultureProvider.CultureClaim, resolved);
                var existing = (await userManager.GetClaimsAsync(user))
                    .FirstOrDefault(c => c.Type == UserSettingRequestCultureProvider.CultureClaim);

                if (existing is not null)
                    await userManager.ReplaceClaimAsync(user, existing, cultureClaim);
                else
                    await userManager.AddClaimAsync(user, cultureClaim);

                await signInManager.RefreshSignInAsync(user);
            }
        }

        return Results.LocalRedirect(ResolveReturnUrl(returnUrl));
    }

    // An unknown/blank culture (crafted POST) falls back to the default rather than pinning an
    // unsupported culture or 500-ing.
    internal static string ResolveCulture(string? culture) =>
        !string.IsNullOrWhiteSpace(culture) && SupportedCultures.Codes.Contains(culture)
            ? culture
            : SupportedCultures.Default;

    // Local rooted paths only (matches ASP.NET IsLocalUrl: a single leading '/', not '//' or '/\'),
    // preserving any query string; rejects absolute/protocol-relative URLs and control-char injection.
    internal static string ResolveReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl)
        && returnUrl[0] == '/'
        && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
        && !returnUrl.Any(char.IsControl)
            ? returnUrl
            : "/";
}
