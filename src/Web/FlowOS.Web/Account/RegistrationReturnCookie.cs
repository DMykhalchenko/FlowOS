// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Account;

// #11551 — the errand a NEW account came to the door with, kept across the name gate. The phone door replaces the return address with the gate (as it does the intent, see RegistrationIntentCookie), so a
// recipient who registered to activate a gift ended on the disciplines gate with the link gone. Only two addresses are kept — a gift's link and a membership's purchase step (D52-X39c: «після входу — та сама
// вкладка»); everything else goes on from the gate as before. Not data-protected, deliberately: what is read back is judged by the same rule as what was written, so a forged value can only name one of
// those two local pages. HttpOnly and short-lived: a gift's link is its credential.
internal static class RegistrationReturnCookie
{
    internal const string Name = "flowos_reg_return";
    private const string CookiePath = "/account";
    private const string GiftPrefix = "/gift/";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    internal static bool IsCarried(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl.Any(char.IsControl))
            return false;

        if (returnUrl.StartsWith(GiftPrefix, StringComparison.Ordinal))
            return GiftCode.TryParse(returnUrl[GiftPrefix.Length..], out var code) && returnUrl.Length == GiftPrefix.Length + code.Value.Length;

        // /s/{slug}/buy/{planId}, with ?gift=1 or nothing after it.
        var query = returnUrl.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0 && returnUrl[query..] != "?gift=1")
            return false;

        var segments = (query >= 0 ? returnUrl[..query] : returnUrl).Split('/');
        return segments is ["", "s", { Length: > 0 } slug, "buy", var plan]
               && slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
               && Guid.TryParseExact(plan, "D", out _);
    }

    /// <summary>Keeps <paramref name="returnUrl"/> when it is one of the two carried addresses.</summary>
    internal static void Remember(HttpContext http, string? returnUrl)
    {
        if (!IsCarried(returnUrl))
            return;

        http.Response.Cookies.Append(Name, returnUrl!, new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = CookiePath,
            MaxAge = Lifetime,
            IsEssential = true
        });
    }

    // The same rule as the intent's: any sign-in that is not creating a new account or passing its gate spends a leftover.
    internal static void ForgetUnlessNewAccount(HttpContext http)
    {
        if (!RegistrationIntentCookie.IsNewAccount(http) && http.Request.Cookies.ContainsKey(Name))
            http.Response.Cookies.Delete(Name, new CookieOptions { Path = CookiePath });
    }

    /// <summary>Read AND spent; null when there is none or it is not a carried address.</summary>
    internal static string? Take(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(Name, out var raw))
            return null;

        http.Response.Cookies.Delete(Name, new CookieOptions { Path = CookiePath });
        return IsCarried(raw) ? raw : null;
    }
}
