// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.PlatformServices;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #11917 (after #11915) — the number a code step names, carried in a sealed HttpOnly cookie instead of the address.
/// An address is written to browser history, server and proxy logs and the Referer of every link followed from the
/// page; a phone number belongs in none of them. One cookie per door, sealed under a purpose of its own, so a
/// payload minted by one door cannot be replayed at another.
///
/// The page reads it only to say «the code went to …». The confirm step never trusts it as the number a code is
/// checked against beyond what its own form already posts, so a forged cookie buys nothing: unreadable or absent,
/// the page drops back to its number step.
/// </summary>
internal static class CodeStepPhoneCookie
{
    internal const string Recovery = "recovery";
    internal const string PhoneSignup = "phone-signup";
    internal const string PhoneChange = "phone-change";

    private static string CookieName(string door) => $"flowos_code_phone_{door}";

    private static string Purpose(string door) => $"FlowOS.Account.CodeStepPhone.{door}";

    // The pages that read it. «/me/settings» redirects to «/settings» (and «/account/settings/security» is its deep link), so the
    // number-change door's cookie cannot be scoped to one of them; it is sealed, HttpOnly and gone in 15 minutes or on confirm.
    private static string PathOf(string door) => door == PhoneChange ? "/" : "/account";

    internal static void Store(HttpContext ctx, IDataProtectionProvider dataProtection, string door, string phone) =>
        ctx.Response.Cookies.Append(
            CookieName(door),
            dataProtection.CreateProtector(Purpose(door)).Protect(phone),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromMinutes(15),
                Path = PathOf(door),
            });

    /// The parsed number, or null when the cookie is absent, expired, tampered with or sealed by a key this server no longer holds.
    internal static string? Read(HttpContext ctx, IDataProtectionProvider dataProtection, string door) =>
        Open(ctx.Request.Cookies[CookieName(door)], dataProtection, door);

    internal static string? Read(IRequestContext request, IDataProtectionProvider dataProtection, string door) =>
        Open(request.GetCookie(CookieName(door)), dataProtection, door);

    private static string? Open(string? sealedPhone, IDataProtectionProvider dataProtection, string door)
    {
        if (string.IsNullOrWhiteSpace(sealedPhone))
            return null;

        try
        {
            var phone = dataProtection.CreateProtector(Purpose(door)).Unprotect(sealedPhone);
            return AccountPhoneKey.TryCreate(phone, out var key) ? key.Value : null;
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    internal static void Clear(HttpContext ctx, string door) =>
        ctx.Response.Cookies.Delete(CookieName(door), new CookieOptions { Path = PathOf(door) });
}
