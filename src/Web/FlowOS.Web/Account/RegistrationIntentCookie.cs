// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Account;

// #6673 — Rides a cookie rather than ReturnUrl: every new-account path except OAuth REPLACES the return address (the
// phone door lands on the name gate, Telegram straight to the first screen (DEC-159), and the name gate always continues to
// disciplines), so an intent folded into ReturnUrl would be lost exactly where it is needed. Every sign-in
// channel finishes in the browser that started it, so a browser cookie survives all of them.
//
// Not data-protected, deliberately: it holds one of three public words, and forging it buys nothing a visitor
// could not get by opening the door with ?intent=.
internal static class RegistrationIntentCookie
{
    internal const string Name = "flowos_reg_intent";
    internal const string QueryKey = "intent";
    private const string CookiePath = "/account";
    private const string NewAccountItem = "FlowOS.RegistrationIntent.NewAccount";
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    internal static bool TryParse(string? value, out RegistrationIntent intent)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "teach": intent = RegistrationIntent.Teach; return true;
            case "host": intent = RegistrationIntent.Host; return true;
            case "learn": intent = RegistrationIntent.Learn; return true;
            default: intent = default; return false;
        }
    }

    internal static string ToQueryValue(RegistrationIntent intent) => intent switch
    {
        RegistrationIntent.Teach => "teach",
        RegistrationIntent.Host => "host",
        RegistrationIntent.Learn => "learn",
        _ => throw new ArgumentOutOfRangeException(nameof(intent), intent, null)
    };

    // Where a NEW account goes first. Null means "the channel's own default" — learn keeps today's path
    // (disciplines gate, then «Актуальне»), so it has no screen of its own.
    internal static string? FirstScreen(RegistrationIntent intent) => intent switch
    {
        RegistrationIntent.Teach => "/activate",
        RegistrationIntent.Host => "/onboarding/host",
        _ => null
    };

    internal static void Remember(HttpContext http, RegistrationIntent intent) =>
        http.Response.Cookies.Append(Name, ToQueryValue(intent), new CookieOptions
        {
            HttpOnly = true,
            Secure = http.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = CookiePath,
            MaxAge = Lifetime,
            IsEssential = true
        });

    // Every sign-in spends a leftover intent (Program.cs → OnSigningIn), EXCEPT the one on a request that is
    // creating a new account or passing its name gate: there the intent is about to be used. Without this, a
    // returning sign-in would leave the cookie alive and the next registration in this browser — on a shared
    // device, somebody else's — would inherit it.
    internal static void MarkNewAccount(HttpContext http) => http.Items[NewAccountItem] = true;

    internal static bool IsNewAccount(HttpContext http) => http.Items.ContainsKey(NewAccountItem);

    internal static void ForgetUnlessNewAccount(HttpContext http)
    {
        if (!IsNewAccount(http) && http.Request.Cookies.ContainsKey(Name))
            http.Response.Cookies.Delete(Name, new CookieOptions { Path = CookiePath });
    }

    internal static void Remember(FlowOS.Web.PlatformServices.IClientStorage storage, RegistrationIntent intent) =>
        storage.TrySet(Name, ToQueryValue(intent), new FlowOS.Web.PlatformServices.ClientCookieOptions(CookiePath, Lifetime));

    internal static RegistrationIntent? Read(FlowOS.Web.PlatformServices.IRequestContext request) =>
        TryParse(request.GetCookie(Name), out var intent) ? intent : null;

    internal static RegistrationIntent? Read(HttpContext http) =>
        http.Request.Cookies.TryGetValue(Name, out var raw) && TryParse(raw, out var intent) ? intent : null;

    // Read AND spent: an intent routes one new account, and must not steer the next registration made
    // in this browser.
    internal static RegistrationIntent? Take(HttpContext http)
    {
        var intent = Read(http);
        if (http.Request.Cookies.ContainsKey(Name))
            http.Response.Cookies.Delete(Name, new CookieOptions { Path = CookiePath });
        return intent;
    }
}
