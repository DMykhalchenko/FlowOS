// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #7537 / DEC-294 item 2 — what the one «Перевірте пошту» screen (password reset and e-mail confirmation)
/// carries between the request that sent the letter and the screen that says so.
///
/// <b>The address is the one the person typed, never a lookup.</b> The reset door answers the same for a
/// registered and an unregistered address (#5249), so the screen cannot ask the user store what to show:
/// it names the string the request carried, sealed into this cookie, and the page that reads it is
/// identical for both. A value that does not open — absent, expired, forged — renders the same sentence
/// without an address, never a raw query value (#5201).
///
/// <b>The 60 seconds belong to the server.</b> The cookie holds the moment of the send and the resend
/// endpoint refuses a post that comes earlier, so a script cannot spend mail faster than the countdown on
/// the screen suggests; the screen's timer only makes the wait visible (same shape as the phone door's
/// <see cref="PendingRegistration"/>).
/// </summary>
internal sealed record MailCheckClock(string? Address, DateTimeOffset SentAtUtc)
{
    internal const string CookieName = "flowos_mail_check";

    public static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan CookieLifetime = TimeSpan.FromMinutes(30);

    // A purpose is a KEY, not a label: a payload sealed under one purpose cannot be opened under another.
    private const string Purpose = "FlowOS.Account.MailCheckClock.v1";

    public int SecondsUntilResend(DateTimeOffset now) =>
        Math.Max(0, (int)Math.Ceiling((SentAtUtc + ResendInterval - now).TotalSeconds));

    internal static void Stamp(HttpContext ctx, IDataProtectionProvider dataProtection, string? address)
    {
        var now = (ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        ctx.Response.Cookies.Append(
            CookieName,
            Seal(dataProtection, new MailCheckClock(address, now)),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/account",
                MaxAge = CookieLifetime,
            });
    }

    internal static string Seal(IDataProtectionProvider dataProtection, MailCheckClock clock) =>
        dataProtection.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(clock));

    internal static MailCheckClock? Read(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        Open(dataProtection, ctx.Request.Cookies[CookieName]);

    internal static MailCheckClock? Read(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection) =>
        Open(dataProtection, request.GetCookie(CookieName));

    internal static int SecondsLeft(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection, IServiceProvider services) =>
        Read(request, dataProtection)?.SecondsUntilResend((services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) ?? 0;

    internal static MailCheckClock? Open(IDataProtectionProvider dataProtection, string? sealedPayload)
    {
        if (string.IsNullOrWhiteSpace(sealedPayload))
            return null;

        try
        {
            return JsonSerializer.Deserialize<MailCheckClock>(
                dataProtection.CreateProtector(Purpose).Unprotect(sealedPayload));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null;
        }
    }

    internal static int SecondsLeft(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        Read(ctx, dataProtection)?.SecondsUntilResend(
            (ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) ?? 0;
}
