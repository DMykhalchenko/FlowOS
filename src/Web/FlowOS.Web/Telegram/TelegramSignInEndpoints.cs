// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Web.Account;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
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

    /// Where the person was when they chose Telegram (a booking sheet, a follow), so the sign-in that ends on
    /// another page of this site ends back there (#7319). Optional: the door posts no return address, and then the
    /// landing is what it always was.
    internal const string ReturnCookie = "flowos-tg-return";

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

        // #5304 — the waiting page's poll. No rate-limiting policy of its own, unlike the mint above:
        // this spends nothing, creates nothing and answers only the browser holding the session
        // secret, so a flood of it costs a row read and can lock nobody out of anything.
        app.MapGet("/account/telegram-signin/status", StatusAsync)
           .AllowAnonymous();
    }

    /// <summary>Where the browser waits. Named here rather than inlined because the endpoint that
    /// redirects to it and the page that must exist at it are two files apart, and #5304 was exactly
    /// that gap: an endpoint nothing ever linked to.</summary>
    internal const string WaitingPath = "/account/telegram-signin/waiting";

    /// <summary>The one URL that finishes a sign-in. Public so the waiting page can put it on screen —
    /// which is the whole of #5304's second cause: it was mapped, it worked, and nothing in the product
    /// ever produced a link to it.</summary>
    internal static string CompletePathFor(string code) =>
        $"/account/telegram-signin/complete?code={Uri.EscapeDataString(code)}";

    private static async Task<IResult> StartAsync(
        HttpContext ctx,
        ITelegramSignInCodeRepository codes,
        IOptions<PlatformTelegramBotOptions> options,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository bindings,
        IPlatformTelegramBotSender telegramSender,
        IReleaseFlagGate releaseFlags,
        TelegramOidcSignIn oidc,
        SendPhoneVerificationCodeHandler sendHandler,
        IDataProtectionProvider dataProtection,
        ILoggerFactory loggerFactory,
        TimeProvider clock,
        FlowOS.Web.Account.ISignInProviderAvailability availability,
        CancellationToken cancellationToken)
    {
        var bot = options.Value;
        // DEC-321: a provider the platform has not verified has no door, even by its plain URL.
        if (!releaseFlags.IsEnabled(ReleaseFlags.AccountTelegramSignIn)
            || !await availability.IsVerifiedAsync(FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderKind.Telegram, cancellationToken).ConfigureAwait(false))
            return Results.Redirect("/account/sign-in?error=telegram_unavailable");

        // #12209 — «Log In With Telegram»: no code, no waiting page, no bot round trip. The return address is remembered the same way, then the browser leaves.
        if (releaseFlags.IsEnabled(ReleaseFlags.AccountTelegramOidc) && oidc.IsConfigured)
        {
            await RememberReturnUrlAsync(ctx, cancellationToken).ConfigureAwait(false);
            return oidc.Begin(ctx);
        }

        if (!bot.IsConfigured)
            return Results.Redirect("/account/sign-in?error=telegram_unavailable");

        // Two independent secrets. The code is public by design — it is carried in a link the person is
        // asked to open — so it cannot also be the thing that proves this browser is the one that asked.
        var code = TelegramSignInCode.DeepLinkPrefix + Base64Url(RandomNumberGenerator.GetBytes(12));
        var sessionSecret = Base64Url(RandomNumberGenerator.GetBytes(32));

        // #5326 — and a THIRD thing, which is neither of the above: it is shown on the waiting page and
        // asked for in the bot, so that following the link stops being enough on its own. Not a secret
        // (see TelegramSignInCode.ConfirmationNumber), but minted from the CSPRNG anyway — a predictable
        // number would let an attacker skip the one step this adds, which costs nothing to prevent here.
        var confirmationNumber = RandomNumberGenerator.GetInt32(0, 100).ToString("D2", CultureInfo.InvariantCulture);

        await codes.AddAsync(
            TelegramSignInCode.Issue(code, Hash(sessionSecret), confirmationNumber, clock.GetUtcNow()),
            cancellationToken)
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

        await RememberReturnUrlAsync(ctx, cancellationToken).ConfigureAwait(false);

        await OfferTheChatTheyAlreadyHaveAsync(
            ctx, userManager, bindings, telegramSender, sendHandler, dataProtection, loggerFactory, cancellationToken)
            .ConfigureAwait(false);

        // #5304 — to OUR OWN waiting page, never to t.me. This used to be
        // `Results.Redirect($"https://t.me/{bot.BotUsername}?start={code}")`, a top-level navigation
        // that replaced the door with Telegram's start-bot page — and the session cookie just written
        // above lives in THIS browser, so once the tab was gone there was nothing left that could spend
        // the code. The deep link is still where the person goes next; the waiting page opens it in a
        // new tab and keeps this one alive to finish in.
        //
        // #5322 — and the redirect is IDENTICAL whether or not the call above found a chat to message.
        // That is the whole reason the cheap path could be built at all: a door that sent one kind of
        // person to a code screen and another to a waiting screen would answer, to anyone who typed a
        // number, both of the questions this door exists not to answer (#5249).
        return Results.Redirect($"{WaitingPath}?code={Uri.EscapeDataString(code)}");
    }

    /// <summary>
    /// #5322 — if the typed number already keys an account the platform bot can message, send the
    /// verification code into that chat, so the person can finish on the waiting page without opening
    /// Telegram at all.
    /// </summary>
    /// <remarks>
    /// <para>DEC-122 (channel order reversed by DEC-152) ruling 5, finally applied to the branch the door LEADS with. Ruling 5 has done
    /// exactly this for the SMS alternative since #5292; the primary key never asked the question, so
    /// every sign-in was a round trip to the bot no matter how many times that person had signed in
    /// before — #5322's points 2, 3 and 4, which are one cause wearing three symptoms.</para>
    ///
    /// <para><b>It sends a CODE and never the deep link, and that is a security boundary rather than a
    /// style.</b> Following a sign-in link finishes the sign-in in the browser that MINTED it. Today
    /// nothing can put such a link in front of anyone but the person who is already at that browser. A
    /// push keyed on a TYPED number would break exactly that: anyone could type a stranger's number and
    /// one tap from the stranger would sign the typist's browser in as them. A code cannot do that — it
    /// is worthless to whoever does not also hold the browser.</para>
    ///
    /// <para>Every failure here is silent, including the absence of a number altogether. The caller
    /// answers identically in all of them, because the difference between "a code was sent" and "there
    /// was nobody to send one to" is precisely the fact this door must not disclose.</para>
    /// </remarks>
    private static async Task OfferTheChatTheyAlreadyHaveAsync(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository bindings,
        IPlatformTelegramBotSender telegramSender,
        SendPhoneVerificationCodeHandler sendHandler,
        IDataProtectionProvider dataProtection,
        ILoggerFactory loggerFactory,
        CancellationToken cancellationToken)
    {
        // Read straight off the form rather than through a [FromForm] parameter: a [FromForm] binding is
        // REQUIRED even when its type is nullable, so a request that arrived without a form — a stale
        // bookmark, a probe — would 400 instead of doing the ordinary thing this endpoint has always
        // done. The number is an optimisation here, not an input the endpoint needs.
        if (!ctx.Request.HasFormContentType)
            return;

        var form = await ctx.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
        if (!AccountPhoneKey.TryCreate(form["PhoneNumber"].ToString(), out var phoneKey))
            return;

        // Step two reads the number from THIS sealed cookie and never from the page, so the waiting
        // page's code field needs to carry nothing — and cannot be made to lie about which number it is
        // confirming. Written even when no code is sent: the person may still finish by SMS from the
        // door, and a pending payload that existed only for the lucky half would be its own oracle.
        // AccountEndpoints' own sanitizer, not a local one. Written as a local copy first, and the copy
        // was WEAKER in a way that mattered: it accepted a protocol-relative `//host`, which starts with
        // '/' and is a well-formed relative URI, and which browsers resolve OFF-SITE. Step two redirects
        // to this stored value directly (`HandlePhoneDoorConfirm`), trusting whoever sealed it — so the
        // copy would have opened a redirect on the auth surface. One sanitizer, and it is the one the
        // other half of this door already uses.
        var returnUrl = AccountEndpoints.SanitizeReturnUrl(form["ReturnUrl"].ToString());
        var invite = form["Invite"].ToString();
        AccountEndpoints.StorePendingRegistration(ctx, PendingRegistration.Protect(dataProtection,
            new PendingRegistration(phoneKey.Value, string.IsNullOrWhiteSpace(invite) ? null : invite.Trim(), returnUrl)));

        var chatId = await PhoneDoorChannel.ResolveActiveTelegramChatIdAsync(
            phoneKey, userManager, bindings, telegramSender.IsConfigured, cancellationToken).ConfigureAwait(false);
        if (chatId is null)
            return;

        try
        {
            var (_, delivered) = await PhoneDoorChannel.SendVerificationCodeViaTelegramAsync(
                chatId.Value, phoneKey, PhoneOtpPurpose.PhoneOwnership, sendHandler, telegramSender,
                PlatformTelegramReplies.VerificationCode, cancellationToken).ConfigureAwait(false);

            // No SMS fallback here, unlike the door's SMS alternative (#5300/ruling 6): this branch is
            // the one the person chose as TELEGRAM, the deep link on the waiting page is still in front
            // of them, and the SMS alternative is one key away on the door. Spending an SMS nobody asked
            // for would be the server picking a channel, which ruling 3 forbids.
            if (!delivered)
            {
                loggerFactory.CreateLogger(typeof(TelegramSignInEndpoints)).LogInformation(
                    "A sign-in code could not be delivered to a bound Telegram chat; the waiting page's deep link is still the way through");
            }
        }
        catch (InvalidOperationException ex)
        {
            // Logged, never rendered — the treatment every send failure on this door already gets. The
            // person's path is unchanged: the waiting page is already on its way to them.
            loggerFactory.CreateLogger(typeof(TelegramSignInEndpoints)).LogWarning(
                ex, "A sign-in code could not be issued for a bound Telegram chat; the door answers as if it had been");
        }
    }

    /// <summary>Has the bot half happened yet? Asked by the waiting page, every couple of seconds, and
    /// answerable only by the browser that minted the code.</summary>
    /// <remarks>
    /// Deliberately NOT a "sign me in" endpoint: it writes nothing, spends nothing, and its Ready answer
    /// only tells the page to navigate to <see cref="CompleteAsync"/>, which is still the one place a
    /// cookie is issued. Keeping the poll read-only is what lets it be unauthenticated and un-throttled.
    /// </remarks>
    private static async Task<IResult> StatusAsync(
        HttpContext ctx,
        ITelegramSignInCodeRepository codes,
        TimeProvider clock,
        string? code,
        CancellationToken cancellationToken)
    {
        var secret = ctx.Request.Cookies[SessionCookie];
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(secret))
            return Results.Json(new TelegramSignInStatus(TelegramSignInProgress.Dead.ToString()));

        var row = await codes.FindByCodeAsync(code, cancellationToken).ConfigureAwait(false);

        // An unknown code answers exactly as a spent or hijacked one does — the collapse
        // TelegramSignInProgress documents, and the same one CompleteAsync makes.
        var progress = row?.ProgressFor(Hash(secret), clock.GetUtcNow()) ?? TelegramSignInProgress.Dead;

        return Results.Json(new TelegramSignInStatus(progress.ToString()));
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
        return await FinishSignInAsync(ctx, signInManager, user, row.IsNewAccountRegistration).ConfigureAwait(false);
    }

    /// <summary>The end of every Telegram sign-in, whichever door found the account: the cookie, then where the person lands. Shared by the code door and the OIDC door (#12209) so the
    /// landing cannot differ between them.</summary>
    internal static async Task<IResult> FinishSignInAsync(HttpContext ctx, SignInManager<FlowOSUser> signInManager, FlowOSUser user, bool isNewAccountRegistration, bool named = false)
    {
        var back = TakeReturnUrl(ctx);
        if (isNewAccountRegistration)
            RegistrationIntentCookie.MarkNewAccount(ctx);
        await signInManager.SignInAsync(user, isPersistent: true).ConfigureAwait(false);

        // DEC-432 — an account born by its Telegram id holds a placeholder name, so it goes to the new-account name gate (DEC-121) first, and the page
        // it came for is remembered for after the gate. One born through OIDC with Telegram's own name goes straight on, as Google's does (#12539).
        if (isNewAccountRegistration && user.KeyKind == AccountKeyKind.Telegram && !named)
        {
            RegistrationReturnCookie.Remember(ctx, back);
            return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, "/settings?active=profile&gate=new-account", RegistrationIntentCookie.Read(ctx)));
        }

        // #7319 — the person chose Telegram from a sheet that has a page to go back to: back they go, new account or not.
        // #11954 — a new account carries the signup_complete marker on whichever screen it lands (the phone door's rule).
        if (back is not null)
            return Results.Redirect(isNewAccountRegistration
                ? SignupCompleteEvent.ForNewAccount(ctx, back, RegistrationIntentCookie.Read(ctx))
                : back);

        // DEC-159 (#6913) — the «secure your account» screen (#5138) is retired: a person who just registered
        // through Telegram goes straight on, like any other sign-in. Their way back in after a lost Telegram account
        // is the number (DEC-116/120), and a password, Google or Meta is offered in Security settings, not as a wall.
        //
        // #6673 — a new account's intent is spent here: it routes the first screen through the same allow-list the
        // other channels use; anything else, or nothing, is «Актуальне» as for a returning sign-in.
        if (!isNewAccountRegistration)
            return Results.Redirect(FacetRoutes.Feed);

        var intent = RegistrationIntentCookie.Take(ctx);
        var firstScreen = intent is { } known && RegistrationIntentCookie.FirstScreen(known) is { } screen
            ? screen
            : FacetRoutes.Feed;
        return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, firstScreen, intent));
    }

    // The sign-in door posts no return address; a sheet over a public page does. Same sanitizer as the other
    // half of the door (a protocol-relative `//host` must never become a redirect), and it runs again on the
    // way out: the cookie is the browser's, so what comes back is not what was written until it is checked.
    internal static async Task RememberReturnUrlAsync(HttpContext ctx, CancellationToken cancellationToken)
    {
        ctx.Response.Cookies.Delete(ReturnCookie);
        if (!ctx.Request.HasFormContentType)
            return;

        var form = await ctx.Request.ReadFormAsync(cancellationToken).ConfigureAwait(false);
        var raw = form["ReturnUrl"].ToString();
        if (string.IsNullOrWhiteSpace(raw))
            return;

        ctx.Response.Cookies.Append(ReturnCookie, AccountEndpoints.SanitizeReturnUrl(raw), new CookieOptions
        {
            HttpOnly = true,
            Secure = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            MaxAge = TelegramLinkCode.Lifetime,
        });
    }

    internal static string? TakeReturnUrl(HttpContext ctx)
    {
        var raw = ctx.Request.Cookies[ReturnCookie];
        ctx.Response.Cookies.Delete(ReturnCookie);
        return string.IsNullOrWhiteSpace(raw) ? null : AccountEndpoints.SanitizeReturnUrl(raw);
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>How a session secret becomes the hash the row stores. Internal rather than private
    /// since #5326: the waiting page renders the confirmation number and must ask the aggregate the
    /// same question this file's endpoints ask, with the same hash — a second implementation of it
    /// would be a second thing to keep in step.</summary>
    internal static string HashSessionSecret(string value) => Hash(value);

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
