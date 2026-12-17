// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

// #5976 / DEC-141 §5 — carries the operator's reason from the sign-in refusal to the sign-in page WITHOUT
// putting it in a query string (#5201: `?error=` is a code, never text). A short-lived, data-protected,
// HttpOnly cookie scoped to the sign-in page: it exists for the one redirect it is written for.
//
// Only a Violation lock's reason is ever written. A Compromise lock writes nothing — there is no reason for
// the person to be shown — so this cookie's absence is also the neutral signal.
internal static class OperatorLockNoticeCookie
{
    internal const string Name = "flowos-lock-notice";
    internal const string SignInPath = "/account/sign-in";
    private const string Purpose = "FlowOS.Account.OperatorLockNotice.v1";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    internal static void Write(HttpContext http, string reason)
    {
        var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        http.Response.Cookies.Append(Name, protector.Protect(reason), new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = SignInPath,
            MaxAge = Lifetime,
            IsEssential = true
        });
    }

    // Read AND spent: a reason shown once is not left in the browser for the next person at the keyboard.
    internal static string? TakeReason(FlowOS.Web.PlatformServices.IRequestContext request, FlowOS.Web.PlatformServices.IClientStorage storage, IDataProtectionProvider dataProtection)
    {
        if (request.GetCookie(Name) is not { Length: > 0 } raw)
            return null;

        storage.TryRemove(Name, SignInPath);
        try
        {
            return dataProtection.CreateProtector(Purpose).Unprotect(raw);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    internal static string? TakeReason(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(Name, out var raw) || string.IsNullOrEmpty(raw))
            return null;

        http.Response.Cookies.Delete(Name, new CookieOptions { Path = SignInPath });
        try
        {
            var protector = http.RequestServices.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
            return protector.Unprotect(raw);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }
}
