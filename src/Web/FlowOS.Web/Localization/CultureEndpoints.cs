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
        // #9985 (a DAST finding, #9892) — a page on another site must not be able to change the language of whoever visits it. The form carries
        // no antiforgery token (it is posted from every layout, anonymous included), so the browser's own statement of where the request came from
        // is read instead.
        if (IsFromAnotherSite(context.Request))
            return Results.StatusCode(StatusCodes.Status403Forbidden);

        var resolved = ResolveCulture(culture);

        context.Response.Cookies.Append(
            CookieRequestCultureProvider.DefaultCookieName,
            CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(resolved)),
            new CookieOptions { Expires = DateTimeOffset.UtcNow.AddYears(1), IsEssential = true, Secure = context.Request.IsHttps });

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

        return Results.LocalRedirect(ResolveReturnUrl(returnUrl, resolved));
    }

    // Every browser that matters sends Sec-Fetch-Site on a form post: «same-origin» from our own page, «none» when the person typed or bookmarked the
    // address. «cross-site» is another site's form, and «same-site» is a sibling subdomain, which is not ours to trust either. A request with no such
    // header is not a browser's cross-site form (one always has it), so it is let through — this is a defence against a victim's browser, not a lock.
    internal static bool IsFromAnotherSite(HttpRequest request) =>
        request.Headers["Sec-Fetch-Site"].ToString().Trim().ToLowerInvariant() is "cross-site" or "same-site";

    // An unknown/blank culture (crafted POST) falls back to the default rather than pinning an
    // unsupported culture or 500-ing.
    internal static string ResolveCulture(string? culture) =>
        !string.IsNullOrWhiteSpace(culture) && SupportedCultures.Codes.Contains(culture)
            ? culture
            : SupportedCultures.Default;

    // Local rooted paths only (matches ASP.NET IsLocalUrl: a single leading '/', not '//' or '/\'),
    // preserving any query string; rejects absolute/protocol-relative URLs and control-char injection.
    // DEC-412 item 3: the switcher leads to the SAME page in the other language. A public page that has both versions goes to its own `/en/…` or root path,
    // whatever address the form was posted from; any other page keeps the address it came from (the cookie decides there).
    internal static string ResolveReturnUrl(string? returnUrl, string culture)
    {
        var local = ResolveReturnUrl(returnUrl);
        var queryAt = local.IndexOfAny(['?', '#']);
        var path = queryAt < 0 ? local : local[..queryAt];
        var tail = queryAt < 0 ? string.Empty : local[queryAt..];
        PublicLanguage.TryStripEnglishPrefix(path, out var rootPath);

        return PublicLanguage.IsPageLike(rootPath) && PublicLanguage.HasEnglish(rootPath)
            ? PublicLanguage.PathIn(rootPath, culture) + tail
            : local;
    }

    internal static string ResolveReturnUrl(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl)
        && returnUrl[0] == '/'
        && (returnUrl.Length == 1 || (returnUrl[1] != '/' && returnUrl[1] != '\\'))
        && !returnUrl.Any(char.IsControl)
            ? returnUrl
            : "/";
}
