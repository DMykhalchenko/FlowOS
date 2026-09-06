// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Telegram;

/// #5136 — the two ends of the sign-in door, and both are ENDPOINTS rather than circuit actions for one
/// reason that has now decided three shapes in this feature: only a real HTTP request can write a cookie.
/// The webhook cannot (it is a different request entirely), and a Blazor circuit cannot either (its
/// response finished long before it became interactive). Minting sets the session secret; completing
/// issues the auth cookie. Neither could live anywhere else.
internal static class TelegramSignInEndpoints
{
    /// The browser's half of the claim. Not the code — the code travels through Telegram and is visible
    /// to anyone the QR is shown to; this never leaves the browser that minted it.
    internal const string SessionCookie = "flowos-tg-signin";

    internal static void MapTelegramSignIn(this IEndpointRouteBuilder app)
    {
        // Rate-limited with its OWN policy, not login's or register's. Three doors, three jobs: login
        // caps guessing an existing account, register caps creating new ones, and this caps MINTING —
        // sharing a counter would let a flood of one lock out another (the #5063 lesson, applied by
        // #5139 to the first two and deliberately left open here because this door did not exist yet).
        app.MapPost("/account/telegram-signin/start", StartAsync)
           .AllowAnonymous()
           .RequireRateLimiting("telegram-signin")
           .DisableAntiforgery();

        app.MapGet("/account/telegram-signin/complete", CompleteAsync)
           .AllowAnonymous();
    }

    private static async Task<IResult> StartAsync(
        HttpContext ctx,
        ITelegramSignInCodeRepository codes,
        IOptions<PlatformTelegramBotOptions> options,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var bot = options.Value;
        if (!bot.IsConfigured)
            return Results.Redirect("/account/sign-in?error=telegram_unavailable");

        // Two independent secrets. The code is public by design — it is carried in a link the person is
        // asked to open — so it cannot also be the thing that proves this browser is the one that asked.
        var code = TelegramSignInCode.DeepLinkPrefix + Base64Url(RandomNumberGenerator.GetBytes(12));
        var sessionSecret = Base64Url(RandomNumberGenerator.GetBytes(32));

        await codes.AddAsync(
            TelegramSignInCode.Issue(code, Hash(sessionSecret), clock.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);
        await codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // HttpOnly so no script can read it; SameSite=Lax because the return from Telegram is a
        // top-level GET to this same site, which Lax permits and Strict would silently break.
        ctx.Response.Cookies.Append(SessionCookie, sessionSecret, new CookieOptions
        {
            HttpOnly = true,
            Secure = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            MaxAge = TelegramLinkCode.Lifetime,
        });

        return Results.Redirect($"https://t.me/{bot.BotUsername}?start={code}");
    }

    private static async Task<IResult> CompleteAsync(
        HttpContext ctx,
        ITelegramSignInCodeRepository codes,
        IPlatformTelegramBindingRepository bindings,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        TimeProvider clock,
        string? code,
        CancellationToken cancellationToken)
    {
        var secret = ctx.Request.Cookies[SessionCookie];
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(secret))
            return Results.Redirect("/account/sign-in?error=telegram_session_lost");

        var row = await codes.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);
        if (row is null)
            return Results.Redirect("/account/sign-in?error=telegram_link_expired");

        long telegramUserId;
        try
        {
            // BOTH halves, checked by the aggregate. A code held by someone who did not mint it is
            // refused here — that is the QR hijack, and it is the only place it can be caught.
            telegramUserId = row.Consume(Hash(secret), clock.GetUtcNow());
        }
        catch (InvalidOperationException)
        {
            // Not distinguished to the browser BEYOND this: the person's next step is the same for
            // expired, spent and wrong-session, and naming which would tell whoever holds a stolen code
            // whether it was ever real.
            return Results.Redirect("/account/sign-in?error=telegram_link_expired");
        }

        var binding = await bindings.FindActiveByTelegramUserIdAsync(telegramUserId, cancellationToken)
            .ConfigureAwait(false);
        if (binding is null)
            return Results.Redirect("/account/sign-in?error=telegram_no_account");

        var user = await userManager.FindByIdAsync(binding.ActorId.Value.ToString()).ConfigureAwait(false);
        if (user is null)
            return Results.Redirect("/account/sign-in?error=telegram_no_account");

        // Spent only once the sign-in is certain to happen: saving earlier would burn the code on a
        // failure the person could otherwise retry.
        await codes.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        ctx.Response.Cookies.Delete(SessionCookie);
        await signInManager.SignInAsync(user, isPersistent: true).ConfigureAwait(false);

        // #5138 — a freshly registered account has no way to prove itself if this Telegram account is
        // ever lost: no password, no linked Google/Meta. An ordinary returning sign-in already has (or
        // has already been offered and skipped) a way and goes straight to the feed as before.
        return Results.Redirect(row.IsNewAccountRegistration ? "/account/secure-your-account" : "/me/feed");
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
