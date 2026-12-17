// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Account;

// D52-X95 (#12891, boards SeekFormGuestPhone and SeekFormGuestCode) — a guest of a «Шукаю» form gives name and number, and the code, in the form's own
// sheet: the phone door's screens for a person who came from such a form are drawn by that form, not by the sign-in page. The door's endpoints are the
// same ones (the sealed cookie, the limiters, the account rules); only where its redirects land differs.
internal static partial class SeekFormDoor
{
    internal const string StepParameter = "phone";
    internal const string ErrorParameter = "phoneError";
    internal const string StepPhone = "phone";
    internal const string StepCode = "code";

    // The form's three routes: a space's, a teacher's and the general one. The path is compared decoded, as the form builds it.
    [GeneratedRegex(@"^(/s/[^/]+|/p/[^/]+)?/шукаю$", RegexOptions.CultureInvariant)]
    private static partial Regex SeekPath();

    internal static bool IsSeekReturn(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl))
            return false;

        var query = returnUrl.IndexOf('?');
        var path = query < 0 ? returnUrl : returnUrl[..query];
        return SeekPath().IsMatch(Uri.UnescapeDataString(path));
    }

    // The form's own address with the door's step (and its error) on it, and without `send`: a bounce back to the form must not send the request
    // of a person who has not been proved yet. Null when the return address is not a «Шукаю» form, or when the screen is the claim letter's (which the
    // sheet does not draw).
    internal static string? ScreenUrl(string? returnUrl, string? phase, string? error, bool claimLetter)
    {
        if (claimLetter || !IsSeekReturn(returnUrl))
            return null;

        var at = returnUrl!.IndexOf('?');
        var path = at < 0 ? returnUrl : returnUrl[..at];
        var query = new List<KeyValuePair<string, string?>>();
        if (at >= 0)
        {
            foreach (var (key, values) in QueryHelpers.ParseQuery(returnUrl[(at + 1)..]))
            {
                if (key is "send" or StepParameter or ErrorParameter)
                    continue;
                foreach (var value in values)
                    query.Add(new(key, value));
            }
        }

        query.Add(new(StepParameter, phase == StepCode ? StepCode : StepPhone));
        if (!string.IsNullOrWhiteSpace(error))
            query.Add(new(ErrorParameter, error));

        return QueryHelpers.AddQueryString(path, query);
    }

    // The sealed attempt lives in a cookie of the door's own path (`/account`), which the form's page never receives; the form's code step needs the number the
    // code went to and the wait before a resend. This is the same sealed payload under a name of the whole site, set only for a «Шукаю» attempt, 15 minutes,
    // HttpOnly, and removed with the attempt. The number is still read from it on the server and never written into an address (#11915).
    internal const string ScreenHintCookie = "flowos_seek_door";

    internal static void StoreScreenHint(HttpContext ctx, string sealedPending) =>
        ctx.Response.Cookies.Append(ScreenHintCookie, sealedPending, new CookieOptions
        {
            HttpOnly = true,
            Secure = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            MaxAge = TimeSpan.FromMinutes(15),
            Path = "/",
        });

    internal static void ClearScreenHint(HttpContext ctx) =>
        ctx.Response.Cookies.Delete(ScreenHintCookie, new CookieOptions { Path = "/" });

    internal static string? PendingPhone(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, request.GetCookie(ScreenHintCookie))?.PhoneKey;

    internal static int ResendSecondsLeft(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection, IServiceProvider services) =>
        PendingRegistration.Unprotect(dataProtection, request.GetCookie(ScreenHintCookie))
            ?.SecondsUntilResend((services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) ?? 0;

    internal static string? PendingPhone(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[ScreenHintCookie])?.PhoneKey;

    internal static int ResendSecondsLeft(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[ScreenHintCookie])
            ?.SecondsUntilResend((ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) ?? 0;
}
