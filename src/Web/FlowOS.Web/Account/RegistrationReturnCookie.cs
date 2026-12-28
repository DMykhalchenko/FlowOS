// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Account;

// #11551 — the errand a NEW account came to the door with, kept across the name gate. The phone door replaces the return address with the gate (as it does the intent, see RegistrationIntentCookie), so a
// recipient who registered to activate a gift ended on the disciplines gate with the link gone. Only four addresses are kept — a gift's link, a membership's purchase step (D52-X39c: «після входу — та
// сама вкладка»), a «Шукаю» form with its chips (D52-X63g: the request is sent on return) and a published plan's «Почати» (D52-J); everything else goes on from the gate as before. Not data-protected, deliberately: what is read back is judged by the same rule as what was written, so a forged value can only name one of
// those four kinds of local page. HttpOnly and short-lived: a gift's link is its credential.
internal static class RegistrationReturnCookie
{
    internal const string Name = "flowos_reg_return";
    private const string CookiePath = "/account";
    private const string GiftPrefix = "/gift/";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);
    private static readonly string[] SeekKeys = ["what", "format", "days", "parts", "level", "city", "district", "send"];

    internal static bool IsCarried(string? returnUrl)
    {
        if (string.IsNullOrEmpty(returnUrl) || returnUrl.Any(char.IsControl))
            return false;

        // DEC-451 (#13667) — /m/{Code}: a person who registered to join a shared membership comes back to the link.
        if (returnUrl.StartsWith("/m/", StringComparison.Ordinal))
            return GiftCode.TryParse(returnUrl["/m/".Length..], out var invite) && returnUrl.Length == "/m/".Length + invite.Value.Length;

        if (returnUrl.StartsWith(GiftPrefix, StringComparison.Ordinal))
            return GiftCode.TryParse(returnUrl[GiftPrefix.Length..], out var code) && returnUrl.Length == GiftPrefix.Length + code.Value.Length;

        if (IsSeekForm(returnUrl) || IsPlanStart(returnUrl))
            return true;

        // #12603 — /p/{slug}/buy/{planId}: the gift of a teacher's plan, the buyer's words kept in the tab while they sign in.
        if (returnUrl.Split('/') is ["", "p", { Length: > 0 } teacher, "buy", var gifted]
            && teacher.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            && Guid.TryParseExact(gifted, "D", out _))
        {
            return true;
        }

        // /s/{slug}/buy/{planId}, with ?gift=1 or nothing after it.
        var query = returnUrl.IndexOf('?', StringComparison.Ordinal);
        if (query >= 0 && returnUrl[query..] != "?gift=1")
            return false;

        var segments = (query >= 0 ? returnUrl[..query] : returnUrl).Split('/');
        return segments is ["", "s", { Length: > 0 } slug, "buy", var plan]
               && slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-')
               && Guid.TryParseExact(plan, "D", out _);
    }

    // #12528 (D52-J) — /p/{slug}?plan={plan}&start=1 or /s/{slug}?plan={plan}&start=1: the published plan a guest pressed «Почати» on. It starts only on
    // the mark of the tap (plan-intent.js), so what is read back can at most open that plan's sheet.
    private static bool IsPlanStart(string returnUrl)
    {
        var query = returnUrl.IndexOf('?', StringComparison.Ordinal);
        if (query < 0)
            return false;

        return returnUrl[..query].Split('/') is ["", "s" or "p", { Length: > 0 } slug]
               && IsSlug(slug)
               && returnUrl[(query + 1)..].Split('&') is [var plan, "start=1"]
               && plan.StartsWith("plan=", StringComparison.Ordinal)
               && plan.Length > "plan=".Length
               && IsSlug(plan["plan=".Length..]);
    }

    private static bool IsSlug(string value) => value.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    // /шукаю, /s/{slug}/шукаю or /p/{slug}/шукаю, the segment escaped as SeekRoutes writes it, with only the form's own keys after it and
    // every value already escaped — so what is read back can only open that form with some chips chosen.
    private static bool IsSeekForm(string returnUrl)
    {
        var query = returnUrl.IndexOf('?', StringComparison.Ordinal);
        var segments = (query >= 0 ? returnUrl[..query] : returnUrl).Split('/');
        var general = segments is ["", var only] && only == FlowOS.Web.Relationships.SeekRoutes.EscapedSegment;
        var addressed = segments is ["", "s" or "p", { Length: > 0 } slug, var form]
            && form == FlowOS.Web.Relationships.SeekRoutes.EscapedSegment
            && slug.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');
        if (!general && !addressed)
            return false;

        if (query < 0)
            return true;

        return returnUrl[(query + 1)..].Split('&').All(pair =>
            pair.Split('=') is [var key, { Length: > 0 } value]
            && SeekKeys.Contains(key, StringComparer.Ordinal)
            && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '%' or '-' or '.' or '_' or '~'));
    }

    /// <summary>Keeps <paramref name="returnUrl"/> when it is one of the three carried addresses.</summary>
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
