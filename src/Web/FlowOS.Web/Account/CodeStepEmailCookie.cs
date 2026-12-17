// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// DEC-432 ruling B (#12166) — the address a letter code went to, and when it went, for the e-mail sheet's code step («надіслали на …»,
/// «Надіслати ще раз через 0:45»). The same shape as <see cref="CodeStepPhoneCookie"/> and for its reason: an address belongs in no
/// URL. Display and pacing only: the confirm step checks the code against the address in its own pending cookie, never this one.
/// </summary>
internal static class CodeStepEmailCookie
{
    internal const string CookieName = "flowos_code_email_add";

    private const string Purpose = "FlowOS.Account.CodeStepEmail.add";

    /// <summary>The wait before another letter, the same interval the phone code keeps.</summary>
    internal static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(60);

    internal sealed record Step(string Email, DateTimeOffset SentAt);

    // «/me/settings» redirects to «/settings», so the cookie cannot be scoped to one page (CodeStepPhoneCookie's phone-change door is "/").
    internal static void Store(HttpContext ctx, IDataProtectionProvider dataProtection, string email, DateTimeOffset sentAt) =>
        ctx.Response.Cookies.Append(
            CookieName,
            dataProtection.CreateProtector(Purpose).Protect($"{sentAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)}|{email}"),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromMinutes(15),
                Path = "/",
            });

    /// The step, or null when the cookie is absent, expired, tampered with or sealed by a key this server no longer holds.
    internal static Step? Read(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        Open(ctx.Request.Cookies[CookieName], dataProtection);

    internal static Step? Read(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection) =>
        Open(request.GetCookie(CookieName), dataProtection);

    private static Step? Open(string? sealedStep, IDataProtectionProvider dataProtection)
    {
        if (string.IsNullOrWhiteSpace(sealedStep))
            return null;

        try
        {
            var raw = dataProtection.CreateProtector(Purpose).Unprotect(sealedStep);
            var bar = raw.IndexOf('|', StringComparison.Ordinal);
            if (bar <= 0 || !long.TryParse(raw[..bar], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
                return null;

            var email = raw[(bar + 1)..];
            return string.IsNullOrWhiteSpace(email) ? null : new Step(email, DateTimeOffset.FromUnixTimeSeconds(seconds));
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
    }

    internal static void Clear(HttpContext ctx) =>
        ctx.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
}
