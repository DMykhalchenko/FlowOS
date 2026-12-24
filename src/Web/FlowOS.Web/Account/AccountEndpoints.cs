// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Components;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Localization;
using FlowOS.Web.Relationships;
using FlowOS.Web.Studios;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Localization;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Web.Account;

public static class AccountEndpoints
{
    // «Актуальне» is the canonical home landing for every facet (page-canon.md §4, owner ruling #6368,
    // reversing #6318's workspace) — sign-in, the returnUrl fallback and Host activation alike.
    private const string AuthenticatedHome = FacetRoutes.Feed;

    // Mirrors FlowOS.Web.Components.FlowClaimTypes; surfaced in the workspace header.
    internal const string StudioNameClaimType = "studio_name";

    public static WebApplication MapAccountEndpoints(this WebApplication app)
    {
        // #5139 — per-SOURCE cap. Identity lockout counts per account and so does nothing against one
        // source walking many accounts, which is what a phone-number key makes worth doing (#5132).
        app.MapPost("/account/login", HandleLogin)
           .AllowAnonymous()
           .RequireRateLimiting("account-login")
           .DisableAntiforgery();

        app.MapPost("/account/logout", HandleLogout)
           .RequireAuthorization()
           // #3235 — the logout form (FlowAccountMenu and the sign-out buttons of the error pages) posts no antiforgery token, like every
           // other account form here; logout was the ONE POST that forgot to disable antiforgery, so its
           // token-less submit was rejected (400) and sign-out silently never ran. Logout CSRF is the
           // lowest-risk of these actions (it only ends a session), and every sibling account POST already
           // disables it — this restores the consistency the missing line broke.
           .DisableAntiforgery();

        app.MapPost("/account/create-studio", HandleCreateStudio)
           .RequireAuthorization()
           .DisableAntiforgery();

        // #5139 — its own counter, not the login one: two doors, two jobs (see the policy, and #5063
        // for the counter that was allowed to serve two).
        // #5236 / DEC-121 — THE door. One field (the phone number), two steps, and the second one
        // decides whether this was a sign-in or a registration. `/account/register` still redirects to
        // the same screen; there is no register MODE any more for it to arrive in.
        app.MapPost("/account/sign-in/phone", HandlePhoneDoorSend)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("account-register");

        // Its own limiter, not the one above: guessing a code and asking for one are different abuse
        // shapes, exactly as #5143 argued for its own split.
        app.MapPost("/account/sign-in/phone/confirm", HandlePhoneDoorConfirm)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("phone-otp-verify");

        // DEC-365 (#7378) — the answer to the phone-claim letter, posted from the page the letter's link opens (a GET never answers: mail scanners open links).
        app.MapPost("/account/phone-claim/resolve", HandlePhoneClaimResolve)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("account-phone-claim");

        // The way OUT of the code step. GET on purpose: it CANCELS an attempt in flight — creates
        // nothing, spends nothing — so the worst a prefetch can do is end an attempt already abandoned.
        app.MapGet("/account/sign-in/phone/restart", HandlePhoneDoorRestart)
           .AllowAnonymous()
           .RequireRateLimiting("account-register");

        // D32-A5 — «Надіслати ще раз»: the same send, for the number the sealed cookie holds, no sooner than
        // 60 s after the last one. Same limiter as the first send.
        app.MapPost("/account/sign-in/phone/resend", HandlePhoneDoorResend)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("account-register");

        // #5236 / DEC-121 — the gate the door stopped asking for. A phone-registered account has a
        // number and nothing else, so the name (required) and a recovery email (optional) are collected
        // here, once, before the disciplines gate.
        app.MapPost("/account/complete-profile", HandleCompleteProfile)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/forgot-password", HandleForgotPassword)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("account-password-reset");

        app.MapPost("/account/forgot-password/resend", HandleForgotPasswordResend)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("account-password-reset");

        // #5225/DEC-120 ruling 3 — the SMS half of the same door. Two routes rather than one with a
        // Method parameter, for the reason #5143 already split its own two phases: an SMS send and a
        // code guess are different abuse shapes needing different rate-limit policies, and a single
        // route can carry only one.
        app.MapPost("/account/forgot-password/phone", HandleForgotPasswordPhone)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("phone-otp-send");

        app.MapPost("/account/forgot-password/phone/confirm", HandleForgotPasswordPhoneConfirm)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("phone-otp-verify");

        app.MapPost("/account/reset-password", HandleResetPassword)
           .AllowAnonymous()
           .DisableAntiforgery();

        // #2649 — there was NO way to change your password. «Безпека» offered exactly two rows, both about
        // linking Google and Facebook; the one thing a security page exists for was not there.
        app.MapPost("/account/change-password", HandleChangePassword)
           .RequireAuthorization()
           .DisableAntiforgery();

        // DEC-295 item 2 (#7539) — «Вийти на всіх інших пристроях». Native POST for the same reason as change-password:
        // the stamp rotation must re-issue THIS session's cookie in the response.
        app.MapPost("/account/sign-out-others", HandleSignOutOthers)
           .RequireAuthorization()
           .DisableAntiforgery();

        // #3887's phone half (/account/update-phone-number) was deleted by #5408/DEC-126: it only ever
        // wrote the CONTACT PhoneNumber type, never the account-key AccountPhoneKey/UserName, had zero
        // callers since the row went read-only in #5138, and repurposing it would have mixed the two
        // phone types. The display-name half was deleted the same way, earlier, in #5323.
        //
        // #5408/DEC-126 — the actual key-change door, an authenticated two-step OTP flow mirroring
        // /account/sign-in/phone's send/confirm split. Native POST for the same reason change-password
        // and change-email are: SetUserNameAsync bumps the security stamp, so the auth cookie must be
        // re-issued in the response, which a Blazor circuit cannot do past the handshake.
        app.MapPost("/account/change-phone-number", HandleChangePhoneNumberStart)
           .RequireAuthorization()
           .DisableAntiforgery()
           .RequireRateLimiting("account-phone-change");

        app.MapPost("/account/change-phone-number/confirm", HandleChangePhoneNumberConfirm)
           .RequireAuthorization()
           .DisableAntiforgery()
           .RequireRateLimiting("account-phone-change-confirm");

        // #5015 — native POST for the same reason /account/change-password is one: the write bumps the
        // security stamp, so the auth cookie must be re-issued in the response.
        //
        // #5063 — its own allowance ("account-email-change"), split off resend-confirmation's below. The
        // two used to share ONE per-account counter (review finding, #5015: both spend outbound mail to a
        // person-supplied address); but this door ALSO runs a CurrentPassword guess on every call, and a
        // shared counter meant a few mistyped passwords spent resend-confirmation's mail budget too. See
        // SecurityExtensions.AddFlowOsRateLimiting's "account-email-change" policy for the full reasoning.
        app.MapPost("/account/change-email", HandleChangeEmail)
           .RequireAuthorization()
           .RequireRateLimiting("account-email-change")
           .DisableAntiforgery();

        // #8379/DEC-378 — step two for an account with no password: the code that went by SMS to its own number.
        app.MapPost("/account/change-email/confirm", HandleChangeEmailConfirm)
           .RequireAuthorization()
           .RequireRateLimiting("account-phone-change-confirm")
           .DisableAntiforgery();

        // DEC-432 ruling B (#12166) — another letter with the code, for a Telegram-keyed account adding its address. The same mail
        // allowance as the first send: both spend a letter to a person-supplied address.
        app.MapPost("/account/change-email/resend-code", HandleChangeEmailResendCode)
           .RequireAuthorization()
           .RequireRateLimiting("account-email-change")
           .DisableAntiforgery();

        // #5015 — the dedicated resend the verify-email page never had. Rate-limited per ACCOUNT, not per
        // IP: the endpoint is authenticated, so the account is the thing to cap, and a shared IP (a studio,
        // a phone network) must not spend someone else's allowance.
        app.MapPost("/account/resend-confirmation", HandleResendConfirmation)
           .RequireAuthorization()
           .RequireRateLimiting("account-email")
           .DisableAntiforgery();

        // #5137 — re-issues this person's auth cookie so a claim that changed in the database reaches
        // their principal. It exists because there is nowhere else it CAN happen: the phone is confirmed
        // by a Telegram webhook (a different request, which cannot touch this person's cookie), and a
        // Blazor Server component cannot set one either — the response is long finished by the time the
        // circuit is interactive. A real HTTP request is the only place a cookie can be rewritten, so the
        // settings surface navigates here with forceLoad when it sees the database and the claim disagree.
        //
        // Safe to call at any time and by anyone signed in: it re-reads the account and re-issues exactly
        // what the claims factory would have issued at sign-in. It grants nothing, and a person who is not
        // confirmed simply gets another cookie that says so.
        app.MapGet("/account/refresh-claims", HandleRefreshClaims)
           .RequireAuthorization();

        // Processing handler lives at a distinct path from the Blazor @page "/account/verify-email"
        // status page; sharing the path raises AmbiguousMatchException on GET (HTTP 500 — see #790).
        // The email confirmation link must point here; the handler redirects back to the page with
        // ?success/?failed for display.
        app.MapGet("/account/confirm-email", HandleVerifyEmail)
           .AllowAnonymous();

        app.MapGet("/account/google-challenge", HandleGoogleChallenge)
           .AllowAnonymous();

        app.MapGet("/account/google-callback", HandleGoogleCallback)
           .AllowAnonymous();

        app.MapPost("/account/link-google", HandleLinkGoogle)
           .RequireAuthorization()
           .DisableAntiforgery();

        // #3349 — the provider returns here after the link challenge. Both link handlers already
        // pointed at these paths; nothing mapped them, so every link attempt ended on a 404.
        app.MapGet("/account/link-google-callback", HandleLinkGoogleCallback)
           .RequireAuthorization();

        app.MapPost("/account/unlink-google", HandleUnlinkGoogle)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapGet("/account/facebook-challenge", HandleFacebookChallenge)
           .AllowAnonymous();

        app.MapGet("/account/facebook-callback", HandleFacebookCallback)
           .AllowAnonymous();

        app.MapGet("/account/complete-facebook-signup", HandleCompleteFacebookSignupPage)
           .AllowAnonymous();

        app.MapPost("/account/complete-facebook-signup", HandleCompleteFacebookSignup)
           .AllowAnonymous()
           .DisableAntiforgery();

        // #4821 — the post-OAuth phone interstitial, reached from Google's and Facebook's new-account
        // branches and chained after HandleCompleteFacebookSignup when Facebook also withheld the email.
        app.MapGet("/account/complete-phone-signup", HandleCompletePhoneSignupPage)
           .AllowAnonymous();

        app.MapPost("/account/complete-phone-signup", HandleCompletePhoneSignup)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("phone-otp-send");

        // #5143/DEC-117 — the form's second phase: verifies the code sent above and only then creates
        // the account. Its own route (not a Code parameter on the same route) so it can carry the
        // "phone-otp-verify" policy instead of "phone-otp-send" — an SMS send and a code guess are
        // different abuse shapes with different limits (PhoneOtpEndpoints, #5147).
        app.MapPost("/account/complete-phone-signup/confirm", HandleCompletePhoneSignupConfirm)
           .AllowAnonymous()
           .DisableAntiforgery()
           .RequireRateLimiting("phone-otp-verify");

        app.MapPost("/account/link-facebook", HandleLinkFacebook)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapGet("/account/link-facebook-callback", HandleLinkFacebookCallback)
           .RequireAuthorization();

        app.MapPost("/account/unlink-facebook", HandleUnlinkFacebook)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/activate-student", HandleActivateStudent)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/activate-teacher", HandleActivateTeacher)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/activate-host", HandleActivateHost)
           .RequireAuthorization()
           .DisableAntiforgery();

        app.MapPost("/account/complete-host-onboarding", HandleCompleteHostOnboarding)
           .RequireAuthorization()
           .DisableAntiforgery();

        return app;
    }

    // #5137 — see the mapping above for why this endpoint has to exist at all.
    private static async Task<IResult> HandleRefreshClaims(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        string? returnUrl)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is not null)
            await signInManager.RefreshSignInAsync(user);

        return Results.Redirect(SanitizeReturnUrl(returnUrl));
    }

    // #5214 — UserName carries the canonical phone since #5135 (FlowOSUser.CreatePlatformUser /
    // CreateTenantUser), but this door's own field is labelled Email and registration still asks
    // for one. PasswordSignInAsync(string, …) resolves by NormalizedUserName with no email
    // fallback, so every account created since #5135 could register but never sign back in.
    // Resolve by email first — what the field promises — falling back to the phone key so a
    // person who instead types their phone number still gets in.
    private static async Task<IResult> HandleLogin(
        HttpContext ctx,
        SignInManager<FlowOSUser> signInManager,
        UserManager<FlowOSUser> userManager,
        [Microsoft.AspNetCore.Mvc.FromForm] LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "missing"));

        var identifier = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(identifier);
        if (user is null && AccountPhoneKey.TryCreate(identifier, out var phoneKey))
            user = await userManager.FindByNameAsync(phoneKey.Value);

        // #5976 / DEC-141 §5 — an operator's lock is disclosed only to someone who proved the password.
        // Identity checks lockout BEFORE it looks at the password, so leaving this to PasswordSignInAsync
        // would answer «this account is locked» (and, for a violation, why) to anyone who types an
        // identifier. A wrong password is the ordinary refusal; the right one is refused by the sign-in
        // manager's choke point and worded by OperatorLockedSignInMiddleware. No failed-attempt is counted
        // either way: the account is already locked.
        if (user is { IsOperatorLocked: true })
        {
            if (!await userManager.CheckPasswordAsync(user, request.Password))
                return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "invalid"));

            throw new OperatorLockedSignInException(user.OperatorLockKind!.Value, user.OperatorLockReason ?? string.Empty);
        }

        // #10610 / DEC-294 K-D2 — a known and an unknown address answer the same however many attempts are
        // made. The hash runs for an unknown address too, so the time does not tell them apart either.
        if (user is null)
        {
            userManager.PasswordHasher.HashPassword(null!, request.Password);
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "invalid"));
        }

        var result = await signInManager.PasswordSignInAsync(
            user,
            request.Password,
            isPersistent: false,
            lockoutOnFailure: true);

        if (result.Succeeded)
        {
            var returnUrl = SanitizeReturnUrl(request.ReturnUrl);
            return Results.Redirect(returnUrl);
        }

        // Brute-force lockout is disclosed only to someone who proved the password (same rule as the
        // operator's lock above); a wrong password on a locked account is the ordinary refusal.
        var error = result.IsLockedOut && await userManager.CheckPasswordAsync(user, request.Password)
            ? "locked"
            : "invalid";
        return Results.Redirect(BuildSignInUrl(request.ReturnUrl, error));
    }

    /// <summary>
    /// #5236 / DEC-121 — step one of the ONE door: take a phone number, send a code, and say nothing
    /// about whether that number is already an account.
    /// </summary>
    /// <remarks>
    /// The silence is the design, not caution. Answering "you already have an account" / "you don't"
    /// here would make this door an oracle for account existence, which is the enumeration class #5249
    /// is open about — and it would answer it to anyone, before any code is proved. So both cases send
    /// a code and land on the same screen, and step two is where the difference finally shows.
    ///
    /// This replaces the email+password+name+phone registration door entirely. Under DEC-116 phone is
    /// the account IDENTIFIER and email/Google/Meta are reserve AUTHENTICATORS; a door that asked for
    /// four things to establish an identity that is one thing was the model unimplemented, not a second
    /// registration path.
    /// </remarks>
    private static async Task<IResult> HandlePhoneDoorSend(
        SendPhoneVerificationCodeHandler sendHandler,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        IPlatformTelegramBotSender telegramSender,
        ILoggerFactory loggerFactory,
        IDataProtectionProvider dataProtection,
        HttpContext ctx,
        [Microsoft.AspNetCore.Mvc.FromForm] PhoneDoorRequest request,
        CancellationToken ct)
    {
        var inviteToken = string.IsNullOrWhiteSpace(request.Invite) ? null : request.Invite.Trim();
        var returnUrl = SanitizeReturnUrl(request.ReturnUrl);

        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return Results.Redirect(PhoneDoorUrl(error: "phone_number_required", invite: inviteToken, returnUrl: returnUrl));

        if (!AccountPhoneKey.TryCreate(request.PhoneNumber, out var phoneKey))
        {
            return Results.Redirect(PhoneDoorUrl(
                error: "phone_number_invalid", invite: inviteToken, returnUrl: returnUrl));
        }

        // D52-X95 (#12891) — a guest of a «Шукаю» form gives the name with the number (owner 15.12), so a new account needs no name gate. The rules are the gate's.
        string? seekName = null;
        if (SeekFormDoor.IsSeekReturn(returnUrl))
        {
            seekName = request.DisplayName?.Trim();
            var nameError = string.IsNullOrWhiteSpace(seekName) ? "display_name_required"
                : seekName.Length > DisplayNameMaxLength ? "display_name_too_long"
                : DisplayNameLooksLikeEmailPattern.IsMatch(seekName) ? "display_name_looks_like_email"
                : null;
            if (nameError is not null)
                return Results.Redirect(PhoneDoorUrl(error: nameError, invite: inviteToken, returnUrl: returnUrl));
        }

        // #5292 / DEC-122 (channel order reversed by DEC-152) ruling 5 — the channel is chosen by which one EXISTS, never by which one
        // failed. A number that already keys an account holding an active PlatformTelegramBinding has a
        // chat the bot can speak into, and speaking into it is free; an SMS to that same number costs
        // money for a proof the person can already give for nothing.
        //
        // Telegram cannot message a person BY NUMBER — only into a chat they started — so this branch is
        // reachable exactly when a binding exists and at no other time. That is why the CHOICE is not a
        // fallback: there is nothing here to retry with. A failed SEND within this branch is a different
        // question, settled by ruling 6 below — the choice above and what happens after it fails are two
        // separate decisions.
        //
        // Nothing about the choice is visible from outside, and that is a stronger requirement than it
        // looks: it governs the FAILURES too, not just the happy path. Found in review of this change —
        // the first version answered a failed SMS with `?error=` while the Telegram branch could not fail
        // visibly at all, so on a stand with a bot and no TurboSMS credential (which is EVERY stand today,
        // #5284) the door answered `phase=code` to numbers that had Telegram and `?error=` to every other
        // number. That is a working unauthenticated oracle for both facts this must not leak: whether the
        // number is registered, and whether that account uses Telegram (#5249).
        //
        // So a delivery failure is never rendered — the treatment recovery already gives it
        // (`HandleForgotPasswordPhone`), and for the same reason; ruling 6 below now also gives it the
        // same SMS fallback recovery does. The one thing that IS surfaced is a stand with no channel at
        // all, below: that answer does not vary by number, so it carries no signal, and it is the one
        // #5284 needed to see.
        // #5297 put this question on the sender itself, next to the send it guards; asking
        // `IOptions<PlatformTelegramBotOptions>` here as well would be a second way to ask one thing,
        // and two callers that can disagree is the defect this same review already found in the binding
        // lookup. One source, and it is the one recovery uses.
        var botConfigured = telegramSender.IsConfigured;
        var telegramChatId = await PhoneDoorChannel.ResolveActiveTelegramChatIdAsync(
            phoneKey, userManager, telegramBindings, botConfigured, ct);

        if (telegramChatId is not null)
        {
            // #5300 / DEC-122 ruling 6 (owner ruling, 2026-09-07) — ruling 3 forbids reacting to a
            // failure the server cannot SEE, not a failure it can. The commonest reason Telegram "does
            // not work" — the person simply does not have it — never reaches this branch at all, because
            // it is only taken when an ACTIVE PlatformTelegramBinding already exists; a send that fails
            // here means the bot itself was blocked or the chat is gone, and SendAsync reports that.
            // Recovery already falls back on exactly this visibility argument (#5290/#5299), for an
            // account proven to have working Telegram; this restores the same guarantee to the sign-in
            // door instead of leaving a phone-keyed, password-less, email-less account with no way out.
            //
            // Texts the code Telegram already minted rather than issuing a second one — the #5299 fix —
            // so FindLatestAsync's CreatedAtUtc/Guid tiebreak can never pick the undelivered row over the
            // one the person is about to receive. The response below is unchanged either way: which
            // channel actually delivered stays invisible, preserving the anti-enumeration guarantee this
            // door exists to keep (#5249).
            var (otp, delivered) = await PhoneDoorChannel.SendVerificationCodeViaTelegramAsync(
                telegramChatId.Value, phoneKey, PhoneOtpPurpose.PhoneOwnership, sendHandler, telegramSender,
                PlatformTelegramReplies.VerificationCode, ct);

            if (!delivered)
            {
                try
                {
                    await sendHandler.SendIssuedAsync(otp, ct);
                }
                catch (InvalidOperationException ex)
                {
                    // Logged, never rendered — same treatment as every other send failure on this door.
                    // Reachable only when the SMS provider is also unconfigured or refuses, which is the
                    // one case #5292 already leaves silent rather than answering `?error=` per-number.
                    loggerFactory.CreateLogger(typeof(AccountEndpoints)).LogWarning(
                        ex, "Sign-in code could not be delivered to the bound Telegram chat, and the SMS fallback failed too; the door answers as if it had been");
                }
            }
        }
        else
        {
            try
            {
                await sendHandler.HandleAsync(
                    new SendPhoneVerificationCodeCommand(phoneKey.Value, PhoneOtpPurpose.PhoneOwnership), ct);
            }
            catch (InvalidOperationException ex)
            {
                // Surfaced ONLY when the platform bot is unconfigured too. That is the case where no
                // number on this stand can reach the Telegram branch, so every number gets this same
                // answer and it says nothing about any of them — and it is a total outage of the door's
                // SMS alternative, which is worth saying out loud. With a working bot the same failure is
                // number-dependent and must stay silent; the person's other key still works.
                if (!botConfigured)
                {
                    return Results.Redirect(PhoneDoorUrl(
                        error: MapOtpErrorCode(ex.Message), invite: inviteToken, returnUrl: returnUrl));
                }

                loggerFactory.CreateLogger(typeof(AccountEndpoints)).LogWarning(
                    ex, "Sign-in SMS could not be sent; the door answers as if it had been");
            }
        }

        // The number rides a sealed HttpOnly cookie as well as the query string, and step two reads the
        // COOKIE. The query copy exists only so the screen can say which number the code went to; if
        // step two trusted it, anyone could post a code against any number they liked and the cookie
        // would be decoration.
        var sealedPending = PendingRegistration.Protect(dataProtection,
            new PendingRegistration(phoneKey.Value, inviteToken, returnUrl,
                (ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow(), seekName));
        StorePendingRegistration(ctx, sealedPending);
        if (seekName is not null)
            SeekFormDoor.StoreScreenHint(ctx, sealedPending);

        return Results.Redirect(PhoneDoorUrl(phase: "code", returnUrl: returnUrl));
    }

    private static async Task<IResult> HandlePhoneDoorResend(
        SendPhoneVerificationCodeHandler sendHandler,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        IPlatformTelegramBotSender telegramSender,
        ILoggerFactory loggerFactory,
        IDataProtectionProvider dataProtection,
        HttpContext ctx,
        CancellationToken ct)
    {
        var pending = PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[PendingRegistrationCookie]);
        if (pending is null)
            return Results.Redirect(ExpiredAttemptUrl(ctx.Request.HasFormContentType ? (string?)ctx.Request.Form["ReturnUrl"] : null, error: null));

        var now = (ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        if (pending.SecondsUntilResend(now) > 0)
        {
            // Too soon: answered exactly like a send, so the screen only shows its (still running) countdown.
            return Results.Redirect(PhoneDoorUrl(phase: "code", returnUrl: pending.ReturnUrl));
        }

        return await HandlePhoneDoorSend(
            sendHandler, userManager, telegramBindings, telegramSender, loggerFactory, dataProtection, ctx,
            new PhoneDoorRequest { PhoneNumber = pending.PhoneKey, Invite = pending.InviteToken, ReturnUrl = pending.ReturnUrl, DisplayName = pending.DisplayName }, ct);
    }

    // #5292's chat lookup and #5290's Telegram send moved to PhoneDoorChannel when #5322 made the
    // sign-in door's Telegram branch a third caller — see that file for why they are shared rather than
    // copied.

    /// <summary>
    /// #5236 / DEC-121 — step two: verify the code, then either sign the person in or create the
    /// account that number now proves. This is the only place in the product where a phone-keyed
    /// account is created, and it cannot run without a verified code — so DEC-117's invariant holds by
    /// construction here rather than by a check that could be forgotten.
    /// </summary>
    private static async Task<IResult> HandlePhoneClaimResolve(
        IPhoneClaimService claims,
        [Microsoft.AspNetCore.Mvc.FromForm] PhoneClaimResolveRequest request,
        CancellationToken ct)
    {
        var outcome = await claims.ResolveAsync(request.Token, request.Answer, ct);
        return Results.Redirect($"{PhoneClaimService.Route}?result={outcome.ToString().ToLowerInvariant()}");
    }

    private static async Task<IResult> HandlePhoneDoorConfirm(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ActivateStudentFacetHandler activateStudent,
        AcceptClientInvitationHandler acceptInvitation,
        ITeacherStudentInvitationClient teacherInvitations,
        IInstructorInvitationClient instructorInvitations,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        IDataProtectionProvider dataProtection,
        IPhoneClaimService phoneClaims,
        IConfiguration configuration,
        [Microsoft.AspNetCore.Mvc.FromForm] PhoneDoorConfirmRequest request,
        CancellationToken ct)
    {
        var pending = PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[PendingRegistrationCookie]);
        if (pending is null || !AccountPhoneKey.TryCreate(pending.PhoneKey, out var phoneKey))
        {
            // Tampered, expired, or sealed by a key this server no longer holds. Nothing here can be
            // partially trusted, so the door starts over — and the unreadable blob goes with it.
            ClearPendingRegistration(ctx);
            return Results.Redirect(ExpiredAttemptUrl(request.ReturnUrl, "phone_session_expired"));
        }

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(PhoneDoorUrl(phase: "code", error: "otp_code_required", returnUrl: pending.ReturnUrl));

        try
        {
            await verifyHandler.HandleAsync(new VerifyPhoneVerificationCodeCommand(phoneKey.Value, request.Code), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(PhoneDoorUrl(
                phase: "code", error: MapOtpErrorCode(ex.Message), returnUrl: pending.ReturnUrl));
        }

        // The code is spent; the pending payload has done its job and must not outlive it.
        ClearPendingRegistration(ctx);

        var existing = await userManager.FindByNameAsync(phoneKey.Value);
        if (existing is not null)
        {
            // #5520 — the same question the create path below asks, asked here too, because a SPLIT that
            // already exists is invisible to the create path: it never runs. Measured on prod 2026-09-09,
            // one number carried both a phone-keyed shell and the person's real email-keyed account, and
            // this branch signed them into the shell — silently, with their Telegram binding, email,
            // password and history sitting on the other account. Nothing anywhere reported it; the door
            // succeeded, so the browser had nothing to show and the person read it as "the code never
            // came".
            //
            // The pair could only be created before #5403's guard existed (it landed 2026-09-08 20:38
            // +0300; the prod pair was created 18:45 the same evening), so this is not a second guard
            // against the same hole — the hole is shut. It is the case that guard cannot reach: the
            // damage it now prevents was already done, and nothing was watching for it.
            //
            // Refusing rather than adopting, for exactly the reason the create path states below: which
            // of the two accounts is the person's is not a question a door can answer from an OTP. But
            // the error is its OWN code rather than reusing phone_held_by_another_sign_in, because the
            // remedy differs — that one asks for a UserName migration, this one for a merge, and giving
            // both the same words would hide the difference from whoever reads the logs next.
            var split = await AccountPhoneConflictLookup
                .FindAsync(userManager, phoneKey, excluding: existing.Id, ct)
                .ConfigureAwait(false);

            // Gated on CONFIRMED. Confirmed means the other account PROVED this number; unconfirmed means
            // it merely typed it, and the OTP just spent above outranks a claim. Refusing on a claim
            // would let anyone lock the rightful owner out of their ONLY key — a phone-keyed account has
            // no password to fall back on (DEC-116) — by typing their number into a registration form.
            if (split is { Confirmed: true })
            {
                ctx.RequestServices.GetRequiredService<ILoggerFactory>()
                    .CreateLogger("FlowOS.Web.Account.PhoneDoor")
                    .LogWarning(
                        "The phone door resolved account {ResolvedAccountId} by its key, but account "
                        + "{OtherAccountId} has CONFIRMED it too. Refusing rather than signing into one "
                        + "of two accounts answering to one identifier; the pair needs a deliberate "
                        + "merge (#5520)",
                        existing.Id,
                        split.AccountId);

                return Results.Redirect(PhoneDoorUrl(
                    error: "phone_split_across_accounts", returnUrl: pending.ReturnUrl));
            }

            // The number resolves to an account — so this was a SIGN-IN, and the person never had to
            // declare which of the two they were doing.
            await signInManager.SignInAsync(existing, isPersistent: false);
            return Results.Redirect(string.IsNullOrWhiteSpace(pending.ReturnUrl) ? "/me/feed" : pending.ReturnUrl);
        }

        // #5403 — the lookup above sees only accounts KEYED by this number. An account created before
        // #5135 holds it in PhoneNumber under an email-shaped UserName and is invisible there, so
        // without this the door creates a SECOND account for a number somebody already holds and signs
        // the person into the empty one. Already realised on production, and invisible from the
        // browser: the door succeeds either way.
        //
        // Refusing rather than adopting, deliberately. Adoption would mean signing the person in and
        // migrating the existing account's UserName to the phone key on the strength of an OTP — but
        // every account this can find had PhoneNumberConfirmed = false on prod, meaning the number is
        // merely CLAIMED by that account, never proved to be its. Adopting on that evidence hands
        // whoever controls the number an account they may not own, with its orders, CRM row and
        // personal data. Refusing is recoverable and says so out loud; the migration those accounts
        // need is deliberate work, not something a door does opportunistically.
        var conflicting = await AccountPhoneConflictLookup
            .FindAsync(userManager, phoneKey, excluding: null, ct)
            .ConfigureAwait(false);

        if (conflicting is not null)
        {
            var phoneDoorLogger = ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Account.PhoneDoor");

            // DEC-432 item 4 — an account keyed by its e-mail or Telegram id that CONFIRMED this number (added in «Безпека» by code, or vouched by
            // Telegram) is found by it: the code just spent proves the same number that account proved, so this is its sign-in, not a second
            // account. A claimed number keeps the letter below. Two accounts that both confirmed it are the split #5520 refuses.
            if (conflicting.Confirmed && KeyWithoutPhone(ctx))
            {
                var second = await AccountPhoneConflictLookup
                    .FindAsync(userManager, phoneKey, excluding: conflicting.AccountId, ct)
                    .ConfigureAwait(false);
                if (second is { Confirmed: true })
                {
                    phoneDoorLogger.LogWarning(
                        "The phone door proved a number CONFIRMED on two accounts, {AccountId} and {OtherAccountId}, neither keyed by it; "
                        + "refusing rather than signing into one of them (#5520, DEC-432)",
                        conflicting.AccountId,
                        second.AccountId);
                    return Results.Redirect(PhoneDoorUrl(error: "phone_split_across_accounts", returnUrl: pending.ReturnUrl));
                }

                if (await userManager.FindByIdAsync(conflicting.AccountId.ToString()) is { } holder)
                {
                    await signInManager.SignInAsync(holder, isPersistent: false);
                    return Results.Redirect(string.IsNullOrWhiteSpace(pending.ReturnUrl) ? "/me/feed" : pending.ReturnUrl);
                }
            }

            // DEC-365 (#7378) — the number is proved, and an email-keyed account holds it. That account's OWNER is the one who can say whether it is theirs:
            // a letter goes to its email, and this door says only that one was sent (and to which masked address). No email on the account, or a letter that
            // could not be sent, is the old refusal — the person is never told a letter is on its way when it is not.
            var claim = await phoneClaims.IssueAndSendAsync(
                conflicting.AccountId, phoneKey, ResolveAccountBaseUrl(ctx.Request, configuration), ct);
            if (claim.Sent)
            {
                phoneDoorLogger.LogInformation(
                    "The phone door proved a number held by account {AccountId} (confirmed: {Confirmed}), whose key is not that number; "
                    + "no second account was created, and the account's owner was asked by letter (DEC-365)",
                    conflicting.AccountId,
                    conflicting.Confirmed);

                return Results.Redirect(PhoneDoorUrl(claimTo: claim.MaskedEmail, returnUrl: pending.ReturnUrl));
            }

            phoneDoorLogger.LogWarning(
                "The phone door proved a number already held by account {AccountId}, whose key is not "
                + "that number (confirmed: {Confirmed}); refusing rather than creating a second "
                + "account, and no claim letter could be sent (no email on the account, or no transport). That account predates #5135 and needs its "
                + "UserName migrated to the phone key (#5403)",
                conflicting.AccountId,
                conflicting.Confirmed);

            return Results.Redirect(PhoneDoorUrl(
                error: "phone_held_by_another_sign_in", returnUrl: pending.ReturnUrl));
        }

        var user = FlowOSUser.CreatePlatformUser(phoneKey, email: null, AttributionCookie.Resolve(ctx));

        // TRUE, and the whole point: the code above proved this number, so the account is created with
        // it ALREADY confirmed. There is no other way to reach this line.
        user.PhoneNumberConfirmed = true;

        // No password and no email — both are RESERVE authenticators under DEC-116, added later from
        // settings, and neither is a thing to ask for at a door whose subject is the number.
        var result = await userManager.CreateAsync(user);
        if (!result.Succeeded)
        {
            return Results.Redirect(PhoneDoorUrl(
                error: ClassifyRegistrationFailure(result), returnUrl: pending.ReturnUrl));
        }

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);

        // #6673 — an invitation is the more specific errand (the door hides the intent line for it too), so an
        // invited registration spends the intent at sign-in rather than carrying it to the name gate.
        // D52-X95 (#12891) — a name given with the number (a «Шукаю» form's sheet) is the account's name: no name gate, so no intent and no return to remember.
        var givenName = pending.InviteToken is null ? pending.DisplayName : null;
        if (pending.InviteToken is null && givenName is null)
            RegistrationIntentCookie.MarkNewAccount(ctx);
        await signInManager.SignInAsync(user, isPersistent: false);
        // #11551 — a recipient who registered to activate a gift comes back to it after the name gate.
        if (pending.InviteToken is null && givenName is null)
            RegistrationReturnCookie.Remember(ctx, pending.ReturnUrl);

        var actorId = PlatformActorId.From(user.Id);

        // The number stands in as the display name for exactly as long as it takes to reach the profile
        // gate, which is the next screen and is not optional. Naming a person after their phone number
        // is the defect #5205 fixed for the email address, so this is a placeholder with a gate behind
        // it, not a default anyone is left holding: the gate asks for the real name before anything else
        // in the product renders it.
        await activateStudent.HandleAsync(new ActivateStudentFacetCommand(actorId, givenName ?? phoneKey.Value), ct);
        // D52-X60a — an account was just made by this request: the founder's welcome, in its language.
        ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(actorId, personsOwnRequest: true);

        if (!string.IsNullOrWhiteSpace(pending.InviteToken))
        {
            try
            {
                // #6652 — the token is a teacher's personal invitation or a studio's client invitation;
                // the spaces are disjoint, so a miss on the first is the cue for the second.
                var landing = await teacherInvitations.PreviewAsync(pending.InviteToken!, ct);
                if (landing.State != TeacherInvitationPreviewState.NotFound)
                    await teacherInvitations.AcceptAsync(pending.InviteToken!, actorId, ct);
                else if ((await instructorInvitations.PreviewAsync(pending.InviteToken!, ct)).State
                         != InstructorInvitationPreviewState.NotFound)
                    await instructorInvitations.AcceptAsync(pending.InviteToken!, actorId, ct);
                else
                    await acceptInvitation.HandleAsync(
                        new AcceptClientInvitationCommand(pending.InviteToken!, actorId, phoneKey.Value), ct);
            }
            catch (InvalidOperationException)
            {
                // The account is real and the person is signed in; an invitation that expired between
                // the click and the code must not undo that.
            }
            catch (System.Data.Common.DbException ex)
            {
                // #13338 — the same holds when the store cannot answer: a database fault after the account was
                // made must not turn the sign-in into a 500. The type that arrives here differs
                // by runtime (measured: net10 reaches the catch above, net11 the raw NpgsqlException).
                ctx.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Account.PhoneDoor")
                    .LogWarning(ex, "The invitation could not be accepted after the phone door made the account");
            }
        }

        // #2636 — fos_evt fires the signup_complete conversion event once on the landing page. Reached
        // ONLY by a genuine new registration, so it cannot over-count a returning person.
        //
        // DEC-121 — the profile gate, THEN disciplines. What the door stopped asking for is asked here:
        // the name, and optionally an email for recovery.
        //
        // #6673 — the intent rides along as the event's parameter; READ, not spent: the name gate below is
        // where it routes, and it is spent there.
        if (givenName is not null)
            return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, string.IsNullOrWhiteSpace(pending.ReturnUrl) ? "/me/feed" : pending.ReturnUrl, null));

        var intent = pending.InviteToken is null ? RegistrationIntentCookie.Read(ctx) : null;
        return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, "/settings?active=profile&gate=new-account", intent));
    }

    /// <summary>
    /// #5236 / DEC-121 — the new-account gate: the name, and optionally an email for recovery.
    /// </summary>
    /// <remarks>
    /// The name is REQUIRED and the email is not, which is the ruling exactly: a person who registered
    /// by phone is currently named after their phone number (the placeholder
    /// <c>HandlePhoneDoorConfirm</c> sets), and being named after a machine-readable key is the defect
    /// #5205 fixed for the email address. A recovery address is a reserve authenticator under DEC-116 —
    /// worth offering at the first moment it is cheap to give, never worth blocking on.
    ///
    /// Email is set WITHOUT a confirmation here on purpose: an unconfirmed address cannot sign anyone
    /// in (`HandleLogin` and #5191's external-login refusal both check `EmailConfirmed`), so an address
    /// typed here is a claim about where a letter should go, not a credential. The confirmation letter
    /// is the existing `/account/resend-confirmation` path from settings.
    /// </remarks>
    private static async Task<IResult> HandleCompleteProfile(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        FlowOS.Web.Practitioner.IPractitionerClient practitionerClient,
        FlowOS.Web.Student.IStudentClient studentClient,
        IEmailConfirmationMailer confirmationMailer,
        IConfiguration configuration,
        [Microsoft.AspNetCore.Mvc.FromForm] CompleteProfileRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // #6673 — the gate refreshes the sign-in when an email is added; that refresh must not spend the intent
        // this gate exists to route by, including on a refusal the person will retry.
        RegistrationIntentCookie.MarkNewAccount(ctx);

        const string Gate = "/settings?active=profile&gate=new-account";

        if (string.IsNullOrWhiteSpace(request.DisplayName))
            return Results.Redirect($"{Gate}&error=display_name_required");

        if (request.DisplayName.Trim().Length > DisplayNameMaxLength)
            return Results.Redirect($"{Gate}&error=display_name_too_long");

        // #5737 — DisplayName lands on the practitioner facet too when one exists, and that copy is
        // PUBLIC (the /practitioners directory, /p/{slug}). Refused here, before either facet is
        // touched, rather than left to PractitionerProfile's own guard: that would rename the student
        // facet and then throw on the practitioner one, leaving the two facets disagreeing.
        if (DisplayNameLooksLikeEmailPattern.IsMatch(request.DisplayName.Trim()))
            return Results.Redirect($"{Gate}&error=display_name_looks_like_email");

        var email = request.Email?.Trim();
        if (!string.IsNullOrWhiteSpace(email))
        {
            // Refused before the rename, not after: a half-applied gate that renamed the person and
            // then rejected their address would send them back to a form that no longer says why.
            if (await userManager.FindByEmailAsync(email) is { } other && other.Id != user.Id)
                return Results.Redirect($"{Gate}&error=email_taken");

            var emailResult = await userManager.SetEmailAsync(user, email);
            if (!emailResult.Succeeded)
                return Results.Redirect($"{Gate}&error={ClassifyRegistrationFailure(emailResult)}");

            // SetEmailAsync bumps the SecurityStamp (same as HandleChangeEmail/HandleChangePassword),
            // so the cookie minted at sign-in — moments earlier, for a phone-door registration — no
            // longer matches it. Without this, the person is silently signed out at the next periodic
            // SecurityStampValidator check (#5407: found as the cause of unexplained forced sign-outs).
            await signInManager.RefreshSignInAsync(user);

            // #3665's loop, applied to the door that now collects the address. An address nobody ever
            // sends a token to can never be confirmed, and an UNCONFIRMED address signs nobody in
            // (HandleLogin, and #5191's external-login refusal) — so without this the recovery email
            // offered here would be recovery that does not work. A failed or unconfigured send must not
            // fail the gate: the account is real and the name is what this screen is actually for.
            var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
            await confirmationMailer.SendAsync(
                email, user.Id.ToString(), token, ResolveAccountBaseUrl(ctx.Request, configuration), ct);
        }

        var actorId = PlatformActorId.From(user.Id);
        var updatedAny = await RenameFacetsAsync(
            () => practitionerClient.SetDisplayNameAsync(actorId, request.DisplayName, ct),
            () => studentClient.SetDisplayNameAsync(actorId, request.DisplayName, ct)).ConfigureAwait(false);

        if (!updatedAny)
            return Results.Redirect($"{Gate}&error=no_profile");

        // #6673 — the gate continues where the door's intent points (teach → /activate, host → /onboarding/host),
        // otherwise to disciplines as before. Both of those pages grant only by their own POST.
        var intentScreen = RegistrationIntentCookie.Take(ctx) is { } intent
            ? RegistrationIntentCookie.FirstScreen(intent)
            : null;
        // #11551 — a page the person came to the door for (a gift's link) is the more specific errand and wins.
        return Results.Redirect(RegistrationReturnCookie.Take(ctx) ?? intentScreen ?? "/me/settings/disciplines");
    }

    /// Abandon the attempt in flight and go back to the number step with the number still filled. The
    /// sealed payload is deleted rather than left to expire: the person has said they are starting over.
    /// An unreadable or absent cookie is not an error — the destination is the same either way.
    private static IResult HandlePhoneDoorRestart(HttpContext ctx, IDataProtectionProvider dataProtection)
    {
        var pending = PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[PendingRegistrationCookie]);
        ClearPendingRegistration(ctx);

        return Results.Redirect(PhoneDoorUrl(returnUrl: pending?.ReturnUrl));
    }

    /// The attempt is gone, so the address comes from the posted form: only a «Шукаю» form is followed, anything else starts over on the sign-in page.
    private static string ExpiredAttemptUrl(string? returnUrl, string? error) =>
        PhoneDoorUrl(error: error, returnUrl: SeekFormDoor.IsSeekReturn(returnUrl) ? returnUrl : null);

    /// One builder for every redirect back onto the door, so the number step and the code step cannot
    /// drift into two different URL shapes. It carries no phone number (#11915): an address is written to
    /// browser history, server and proxy logs and the Referer of every link followed from the page. The
    /// code step reads the number from the sealed pending cookie (`DoorPendingPhone`); the number step gets
    /// it back from the browser's own memory of the last submit (`auth-phone-memory.js`, #5322).
    private static string PhoneDoorUrl(
        string? phase = null, string? error = null,
        string? invite = null, string? returnUrl = null, string? claimTo = null)
    {
        // D52-X95 (#12891) — a person who came from a «Шукаю» form sees the door's steps in that form's sheet.
        if (SeekFormDoor.ScreenUrl(returnUrl, phase, error, claimLetter: !string.IsNullOrWhiteSpace(claimTo)) is { } seekScreen)
            return seekScreen;

        var url = "/account/sign-in";
        var sep = '?';
        void Add(string name, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;
            url += $"{sep}{name}={Uri.EscapeDataString(value)}";
            sep = '&';
        }

        Add("phase", phase);
        Add("error", error);
        Add("invite", invite);
        Add("ReturnUrl", returnUrl);
        if (!string.IsNullOrWhiteSpace(claimTo))
        {
            Add("claim", "sent");
            Add("to", claimTo);
        }
        return url;
    }

    /// The sealed payload is deliberately NOT in this URL. Encrypted or not, a URL is written to
    /// browser history, to the Referer of anything the page loads, and to any proxy or access log that
    /// records a request line — none of which should hold a registration in flight. It rides an
    /// HttpOnly cookie instead, which is also why the code step needs no hidden field for it: the
    /// browser cannot read it, script cannot reach it, and it is deleted the moment it is spent.
    internal const string PendingRegistrationCookie = "flowos_pending_registration";

    internal static void StorePendingRegistration(HttpContext ctx, string sealedPending) =>
        ctx.Response.Cookies.Append(PendingRegistrationCookie, sealedPending, new CookieOptions
        {
            HttpOnly = true,
            Secure = ctx.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            // Long enough to read an SMS and type six digits, short enough that an abandoned attempt
            // does not leave a password sealed in a browser overnight.
            MaxAge = TimeSpan.FromMinutes(15),
            Path = "/account",
        });

    /// The number the code went to, read from the sealed pending cookie — never from the address (#11915).
    /// Null when the cookie is absent, expired or sealed by a key this server no longer holds.
    internal static string? DoorPendingPhone(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[PendingRegistrationCookie])?.PhoneKey;

    internal static string? DoorPendingPhone(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, request.GetCookie(PendingRegistrationCookie))?.PhoneKey;

    internal static int DoorResendSecondsLeft(FlowOS.Web.PlatformServices.IRequestContext request, IDataProtectionProvider dataProtection, TimeProvider clock) =>
        PendingRegistration.Unprotect(dataProtection, request.GetCookie(PendingRegistrationCookie))?.SecondsUntilResend(clock.GetUtcNow()) ?? 0;

    /// Seconds the code step still has to wait before «Надіслати ще раз» opens; 0 when the cookie is gone.
    internal static int DoorResendSecondsLeft(HttpContext ctx, IDataProtectionProvider dataProtection) =>
        PendingRegistration.Unprotect(dataProtection, ctx.Request.Cookies[PendingRegistrationCookie])
            ?.SecondsUntilResend((ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) ?? 0;

    private static void ClearPendingRegistration(HttpContext ctx)
    {
        ctx.Response.Cookies.Delete(PendingRegistrationCookie, new CookieOptions { Path = "/account" });
        SeekFormDoor.ClearScreenHint(ctx);
    }

    private static async Task<IResult> HandleCreateStudio(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ITenantRepository tenantRepository,
        CreateHallHandler halls,
        IStringLocalizer<PublicResource> localizer,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // Already owns a studio — nothing to provision.
        if (user.TenantId is not null)
            return Results.Redirect(AuthenticatedHome);

        // #12190 — the default name and address come from the person's name or a confirmed address, never the key: a Telegram- or
        // phone-keyed account with neither gets the fallback studio name and the «studio» address, not «tg-…» or «+380…».
        var identity = AccountIdentity.Of(user, displayName: null);
        var email = identity.ConfirmedEmail ?? string.Empty;
        var displayName = identity.DoorName ?? string.Empty;
        var studioName = BuildStudioName(displayName, localizer);

        await ProvisionStudioForUserAsync(
            user, displayName, studioName, email, userManager, roleManager, tenantRepository, halls, cancellationToken);
        // D52-X60a — a space's role just appeared (this door bypasses HostProvisioning, so it queues the welcome itself).
        ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueTeaching(PlatformActorId.From(user.Id));

        // Reissue the auth cookie so the new tenant and role claims take effect immediately.
        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect(AuthenticatedHome);
    }

    // Single provisioning path shared by registration and create-studio: assigns a new
    // tenant to the user, creates the tenant, gives it its default SPACE, grants the Host facet role,
    // and records the studio_name claim surfaced in the workspace header.
    //
    // #4734 — `studioName` is now resolved by the CALLER, not recomputed here from `displayName`.
    // HandleCompleteHostOnboarding has a dedicated "Studio name" field (page-canon: step 1, "Next"
    // disabled until non-empty) — a host who types "Синтез Йога" there means the studio to be named
    // exactly that, not "Синтез Йога's Studio"/"Студія «Синтез Йога»". Only HandleCreateStudio, which
    // has no studio-name input at all (it derives `displayName` from the person's own email), still
    // needs BuildStudioName's synthesized default. Collapsing both into one unconditional
    // BuildStudioName(displayName) call here is what silently mangled every wizard-typed studio name.
    internal static async Task<HallId> ProvisionStudioForUserAsync(
        FlowOSUser user,
        string displayName,
        string studioName,
        string email,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ITenantRepository tenantRepository,
        CreateHallHandler halls,
        CancellationToken cancellationToken,
        string? spaceName = null,
        int? spaceCapacity = null,
        string? explicitSlug = null)
    {
        var tenantId = TenantId.New();
        user.AssignTenant(tenantId);
        await userManager.UpdateAsync(user);

        var slug = explicitSlug ?? await ReserveStudioSlugAsync(tenantRepository, displayName, email, cancellationToken);

        // The tenant AND its default space, together (#2534, #2603). This used to be two steps written
        // out here, which made the "a studio always has a space" rule true only of studios that came
        // through registration — and the demo seed, which does not, produced spaceless studios that could
        // not hold a single class. Both doors now go through StudioProvisioning. spaceName/spaceCapacity
        // (#2564) let the host onboarding wizard's own first-space step pass real values through this
        // same shared path instead of duplicating provisioning logic.
        var firstHall = await StudioProvisioning.CreateStudioAsync(
            tenantRepository, halls, tenantId, studioName, slug, cancellationToken, spaceName, spaceCapacity, email);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Host))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Host));

        await userManager.AddToRoleAsync(user, FlowOSRoles.Host);
        await userManager.AddClaimAsync(user, new Claim(StudioNameClaimType, studioName));

        return firstHall;
    }

    // Every account starts as a Student (human-first facet model, TRC-HUMAN-FIRST-SPEC-001); Host/Teacher
    // are deliberate LATER activations, never a sign-up default. This is the ONE place that grants the
    // Student role AND provisions the StudentProfile, shared by every sign-up door (email/password + the two
    // social ones) so they cannot diverge. They did diverge (#3225): social sign-up called
    // ProvisionStudioForUserAsync instead, so a Google/Facebook account had a Host tenant but NO
    // StudentProfile — and the student disciplines onboarding gate then threw student.profile_not_found,
    // stranding the account. ActivateStudentFacet is idempotent (returns the existing profile), so calling
    // this for an account that already has one is safe.
    // #5136 — internal rather than private so the Telegram sign-in door can provision the same way every
    // other door does, instead of growing a second copy of "what a new account gets". The same reason
    // RenameFacetsAsync is internal: one helper, called from wherever an account is born.
    internal static async Task ProvisionStudentForNewUserAsync(
        FlowOSUser user,
        string displayName,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        CancellationToken ct)
    {
        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);
        await activateStudent.HandleAsync(
            new ActivateStudentFacetCommand(PlatformActorId.From(user.Id), displayName), ct);
    }

    // #4734 — this used to be a hardcoded English template ("{0}'s Studio" / "My Studio"), so a studio
    // provisioned while browsing in Ukrainian got its permanent Name stored with an untranslated English
    // possessive suffix baked onto a Ukrainian display name ("Синтез Йога's Studio") — reported live via
    // a community screenshot. Localized via the CURRENT request culture at provisioning time (resolved
    // through the injected IStringLocalizer<PublicResource>), since this name is written once and persisted
    // as the tenant's Name — there is no later render pass that could apply the right locale instead.
    internal static string BuildStudioName(string fullName, IStringLocalizer<PublicResource> localizer)
    {
        var trimmed = fullName.Trim();
        return trimmed.Length == 0
            ? localizer["Register.DefaultStudioNameFallback"]
            : localizer["Register.DefaultStudioName", trimmed];
    }

    internal static string BuildStudioSlug(string fullName, string email)
    {
        var source = Slugify(fullName);
        if (source.Length == 0)
            source = Slugify(email.Contains('@') ? email[..email.IndexOf('@')] : email);

        return source.Length == 0 ? "studio" : source;
    }

    private static async Task<string> ReserveStudioSlugAsync(
        ITenantRepository tenantRepository,
        string fullName,
        string email,
        CancellationToken cancellationToken)
    {
        var baseSlug = BuildStudioSlug(fullName, email);
        var candidate = baseSlug;
        var suffix = 1;

        while (await tenantRepository.FindBySlugAsync(candidate, cancellationToken) is not null)
        {
            suffix++;
            candidate = $"{baseSlug}-{suffix}";
        }

        return candidate;
    }

    // DEC-414: the one derivation. It used to keep Cyrillic letters (char.IsLetterOrDigit), so a studio named in Ukrainian got a Cyrillic address.
    private static string Slugify(string value) => FlowOS.BuildingBlocks.Domain.Slugs.SlugDerivation.Derive(value);

    private static async Task<IResult> HandleForgotPassword(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] ForgotPasswordRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var user = await userManager.FindByEmailAsync(request.Email.Trim());
            if (user is not null)
            {
                // #5249 — the token and the SMTP round-trip used to happen HERE, on the request thread,
                // and only for an address that exists. That made the response's DURATION the oracle its
                // BODY was written to deny: measured from outside staging, a median of 0.53s registered
                // against 0.16s unregistered over seven interleaved pairs, the two sets not overlapping
                // at all. Everything after the lookup is handed to the deferred queue instead, so this
                // branch and the empty one now differ by microseconds.
                //
                // The base URL is resolved HERE because it is read off the request, which is gone by the
                // time the work runs. The user is re-read by id inside the work's own scope for the
                // mirror-image reason: this scope's UserManager is disposed with the request.
                var baseUrl = ResolveAccountBaseUrl(ctx.Request, configuration);
                var userId = user.Id;

                // The CULTURE is captured here for the same reason the base URL is. The mailer composes
                // its subject and body through IStringLocalizer, i.e. off the ambient culture, which the
                // request localization middleware sets per request and a pooled background thread does
                // not have — so without this the letter that used to arrive in the visitor's language
                // would arrive in the process's. That is #4681's lesson exactly, and NotificationCulture
                // is the same instrument it left behind.
                var culture = CultureInfo.CurrentUICulture.Name;

                deferredWork.Enqueue("account.password_reset_mail", async (services, ct) =>
                {
                    using var rendering = NotificationCulture.Render(culture);

                    var users = services.GetRequiredService<UserManager<FlowOSUser>>();
                    var deferredUser = await users.FindByIdAsync(userId.ToString());
                    if (deferredUser is null)
                        return;

                    var token = await users.GeneratePasswordResetTokenAsync(deferredUser);
                    await services.GetRequiredService<IPasswordResetMailer>()
                                  .SendAsync(deferredUser.Email!, token, baseUrl, ct);
                });
            }
        }

        // Always redirect to the same "sent" state to avoid user enumeration — INCLUDING when the send
        // failed. The answer the page gives is deliberately independent of whether the address exists and
        // of whether the mail left the building; branching on either would turn this form into an oracle
        // for which addresses are registered. The failure is recorded in the log by the mailer, which is
        // where an operator can act on it, and is not surfaced here. Since #5249 the independence covers
        // the response's DURATION too, which this comment used to be silent about while the code leaked it.
        //
        // #7537 — the «Перевірте пошту» screen names the address THIS request carried and keeps the 60 s of its
        // resend; both ride a sealed cookie (MailCheckClock), stamped for any non-empty address, registered or
        // not, so the screen that follows is the same for both. Nothing is read from the user store for it.
        if (!string.IsNullOrWhiteSpace(request.Email))
            MailCheckClock.Stamp(ctx, dataProtection, ShownAddress(request.Email));

        return Results.Redirect("/account/forgot-password?sent=true");
    }

    // #7537 — «Надіслати ще раз» of the reset letter: the same send, to the address the sealed cookie holds, no sooner
    // than 60 s after the last one. Too early is answered exactly like a send (the screen, the countdown still running),
    // so the door gives a script nothing to tell the two apart by; no cookie sends the person back to the form.
    private static async Task<IResult> HandleForgotPasswordResend(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        IDataProtectionProvider dataProtection)
    {
        var pending = MailCheckClock.Read(ctx, dataProtection);
        if (pending?.Address is not { } address)
            return Results.Redirect("/account/forgot-password");

        var now = (ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        if (pending.SecondsUntilResend(now) > 0)
            return Results.Redirect("/account/forgot-password?sent=true");

        return await HandleForgotPassword(ctx, userManager, deferredWork, configuration, dataProtection, new ForgotPasswordRequest(address));
    }

    // The address as the screen shows it: what the person typed, trimmed and capped, so the cookie stays small.
    private static string ShownAddress(string typed)
    {
        var trimmed = typed.Trim();
        return trimmed.Length <= 254 ? trimmed : trimmed[..254];
    }

    /// <summary>
    /// #5225/DEC-120 — reserve-channel recovery, phase one. An account created through the Telegram
    /// door (#5136) has neither a password nor an email, so the reset-link half above has nothing to
    /// offer it; proving the number again through the reserve channel (DEC-117, #5147) is what lets
    /// such a person back in. #5290/DEC-122 picks WHICH reserve channel: an active
    /// <see cref="PlatformTelegramBinding"/> is checked before either send, and covers exactly the
    /// account this door was written for — one the Telegram door already issued a binding to.
    ///
    /// A failed Telegram send falls back to SMS — the pattern #5300/DEC-122 ruling 6 later brought to the
    /// SIGN-IN door too, once the owner settled that ruling 3 forbids reacting to a failure the server
    /// cannot SEE, not a failure it can. Here the binding already PROVES the account has a working
    /// Telegram account; a failed send means the platform bot itself is unconfigured or unreachable,
    /// which is exactly the kind of failure <see cref="IPlatformTelegramBotSender.SendAsync"/> can and
    /// does report. Recovery has no visible choice to protect in the first place (DEC-120 ruling
    /// 3 — one door, one field), so falling back here restores the guarantee this task must not regress:
    /// every account this door already served (DEC-120) keeps being served by it.
    /// </summary>
    private static async Task<IResult> HandleForgotPasswordPhone(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IDeferredWork deferredWork,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] ForgotPasswordPhoneRequest request)
    {
        // ReturnUrl is read from the form, never declared on the request record — the same trap #2168
        // (`Invite`) and #5205 (`FullName`) each hit on their own door. The form mapper treats a
        // declared property as MANDATORY, so a post omitting it is rejected as 400 before the handler
        // runs and the person meets an error page instead of the door. Measured here too: these tests
        // landed on /error/400 until it moved.
        var returnUrl = ReadRecoveryReturnUrl(ctx);

        // A malformed SHAPE is reported, unlike everything below it. It has to be: it says nothing
        // about which numbers are registered (the string never reached a lookup), and silence would
        // leave someone who mistyped waiting for a code that was never going to be sent. Reticence is
        // owed to facts about accounts, not to typos.
        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.Redirect(ForgotPasswordPhoneStepUrl(returnUrl, "phone_number_invalid"));

        var user = await userManager.FindByNameAsync(phoneKey.Value);
        if (user is not null)
        {
            // #5249 — everything below runs AFTER this response, for the same reason the reset-mail half
            // of this door defers its SMTP round-trip. A binding lookup plus a Telegram send plus a
            // possible SMS fallback is work only a REGISTERED number causes, so leaving it on the request
            // thread put the existence bit into the response's duration — the one question this door's
            // single constant answer exists to refuse. Enqueuing costs microseconds, so a registered and
            // an unregistered number now differ by the lookup above, which both of them pay.
            //
            // Nothing here needs the request: the number is a value, the actor is an id, and every
            // service is resolved from the work's OWN scope because this one dies with the response.
            var actorId = PlatformActorId.From(user.Id);
            var registeredPhone = phoneKey;

            deferredWork.Enqueue("account.recovery_code", async (services, ct) =>
            {
                var sendHandler = services.GetRequiredService<SendPhoneVerificationCodeHandler>();
                var telegramBindings = services.GetRequiredService<IPlatformTelegramBindingRepository>();
                var telegramSender = services.GetRequiredService<IPlatformTelegramBotSender>();
                var loggerFactory = services.GetRequiredService<ILoggerFactory>();

                try
                {
                    // #5290/DEC-122 ruling 5 — Telegram verifies for free, SMS costs money. An account created
                    // through the Telegram door (TelegramSignInRegistration) is issued its PlatformTelegramBinding
                    // in the same operation that creates the user, so exactly the population DEC-120 wrote this
                    // SMS branch for is the population where the free channel is already guaranteed. Choose the
                    // channel here, before either send — the SMS command below stays untouched either way.
                    //
                    // An active binding's TelegramChatId is never null (Activate sets both in the same call,
                    // and ListActiveByActorAsync already filters to ActivatedAtUtc != null) — FirstOrDefault
                    // alone is the whole lookup, nothing further to guard against.
                    var activeBindings = await telegramBindings.ListActiveByActorAsync(actorId, ct);
                    var binding = activeBindings.FirstOrDefault();

                    // #5297 — checked BEFORE minting anything, not just relied on via SendAsync's return
                    // value: an unconfigured bot is a synchronous no-op with no I/O between it and the SMS
                    // fallback's own GetUtcNow(), which is exactly the shape that made two issued codes land
                    // within the same instant and race FindLatestAsync's ordering. The same guard
                    // SendPhoneVerificationCodeHandler already applies to ISmsSender before minting an SMS code.
                    if (binding is not null && telegramSender.IsConfigured)
                    {
                        var (otp, delivered) = await PhoneDoorChannel.SendVerificationCodeViaTelegramAsync(
                            binding.TelegramChatId!.Value, registeredPhone, PhoneOtpPurpose.PhoneOwnership,
                            sendHandler, telegramSender, PlatformTelegramReplies.RecoveryCode, ct);

                        // #5299 — the SMS carries the code Telegram could not deliver, not a fresh one.
                        // #5297 closed the shape where the fallback minted a SECOND code within the same
                        // instant, but only for the dominant cause (no bot token); a genuine send failure —
                        // the person blocked the bot, deleted the account, the API threw — still reaches
                        // here with a persisted code in hand. Minting another would leave two rows for one
                        // phone, only one of them delivered, and FindLatestAsync orders by CreatedAtUtc with
                        // a random-Guid tiebreak: on a tie it can pick the undelivered one, refusing the
                        // person's real code AND spending one of their five attempts. There is nothing to
                        // choose between the two codes, so there is no second code.
                        if (!delivered)
                            await sendHandler.SendIssuedAsync(otp, ct);
                    }
                    else
                    {
                        await sendHandler.HandleAsync(
                            new SendPhoneVerificationCodeCommand(registeredPhone.Value, PhoneOtpPurpose.PhoneOwnership), ct);
                    }
                }
                catch (InvalidOperationException ex)
                {
                    // Logged, never rendered — the treatment a failed reset-mail already gets on the other
                    // half of this door. Surfacing it would answer "does this number have an account",
                    // because a number with no account never reaches this call at all.
                    loggerFactory.CreateLogger(typeof(AccountEndpoints)).LogWarning(
                        ex, "Recovery code could not be sent; the door answers as if it had been");
                }
            });
        }

        // One answer on every path: no account, refused send, or a code on its way. Nothing is sent
        // when no account carries the number, so no message is ever bought for a number nobody
        // registered — and the form still cannot be used to find out which numbers those are. Since
        // #5249 that holds for how LONG the answer takes as well as for what it says.
        // Stored for every number, registered or not, so the page cannot tell the two apart.
        CodeStepPhoneCookie.Store(ctx, dataProtection, CodeStepPhoneCookie.Recovery, phoneKey.Value);
        return Results.Redirect(ForgotPasswordCodeStepUrl(returnUrl));
    }

    /// <summary>
    /// #5290 — the Telegram half of the channel choice. Issues the code through
    /// <see cref="SendPhoneVerificationCodeHandler.IssueAsync"/> — the same aggregate and the same
    /// persist-before-send ordering the SMS path uses, so <see cref="PhoneVerificationCode"/>'s own
    /// invariants live in one place regardless of channel. The confirm step
    /// (<see cref="HandleForgotPasswordPhoneConfirm"/>) is channel-agnostic — it matches a code against a
    /// phone, never against how the code arrived — so the two channels stay interchangeable there too.
    ///
    /// Takes an already-resolved <paramref name="chatId"/> rather than looking one up itself: a caller
    /// whose response may not depend on whether an account or a binding exists (the sign-in door, #5289,
    /// unlike recovery where the account is already known to exist) makes that lookup on its own side and
    /// decides what to show either way — this method only ever runs the send. Returns whether the
    /// Telegram send actually succeeded (unlike issuance, which always happens) AND the code it issued:
    /// a caller that gets <see langword="false"/> back has a persisted, unspent code and must decide
    /// what to do about delivery — both doors now text THAT code rather than minting a second one
    /// (recovery since #5299, the sign-in door since #5300/DEC-122 ruling 6), which is why the code comes
    /// back and not just the verdict.
    ///
    /// <paramref name="composeMessage"/> is the caller's, because the two doors are not doing the same
    /// thing to the person: recovery is getting them back INTO an account, the door is confirming a
    /// number that may not have one yet, and a message that said the wrong one of those would be worse
    /// than a generic one. The lifetime sentence stays in both (#5292) — a code that expires without
    /// saying so invites a retry that costs another send.
    /// </summary>

    /// <summary>
    /// #5225/DEC-120 — phase two: verify the code and sign in to the account that number keys. It does
    /// not change the number and nothing here can: recovery unlocks an account, it never moves the key
    /// (DEC-116, unchanged — a number changes only by proving ownership of the NEW number).
    /// </summary>
    private static async Task<IResult> HandleForgotPasswordPhoneConfirm(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        [Microsoft.AspNetCore.Mvc.FromForm] ForgotPasswordPhoneConfirmRequest request,
        CancellationToken cancellationToken)
    {
        var returnUrl = ReadRecoveryReturnUrl(ctx);

        // Shape first, and for a sharper reason than in phase one: the hidden phone field is
        // server-generated, so a malformed value here is tampering rather than a typo. Start the door
        // over rather than carry an unvalidated string into a page that would render it as "the number
        // we texted".
        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.Redirect(ForgotPasswordPhoneStepUrl(returnUrl, "phone_number_invalid"));

        var codeStep = ForgotPasswordCodeStepUrl(returnUrl, RecoveryCodeInvalid);

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(codeStep);

        // Looked up BEFORE the code is verified, for two independent reasons. (1) Verifying CONSUMES
        // the one-time code, and with no account to sign in to it would be spent for nothing. (2)
        // VerifyPhoneVerificationCodeHandler calls IAccountPhoneConfirmation.ConfirmAsync as a side
        // effect of succeeding, flipping PhoneNumberConfirmed on whatever account carries this number —
        // a write this door has no business making when it is about to refuse anyway.
        var user = await userManager.FindByNameAsync(phoneKey.Value);
        if (user is null)
            return Results.Redirect(codeStep);

        try
        {
            await verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, request.Code), cancellationToken);
        }
        catch (InvalidOperationException)
        {
            // EVERY verify failure collapses to the one code, unlike HandleCompletePhoneSignupConfirm,
            // which maps each domain error to its own copy through MapOtpErrorCode. That door has
            // already told the visitor whether the number is registered (`phone_already_registered`),
            // so its detail gives nothing away; here it IS the secret. `auth.phone_otp_not_found` means
            // no code was ever sent, which means no account carries this number, and
            // `auth.phone_otp_attempts_exceeded` leaks the same fact one step later — an unregistered
            // number can never reach it. So the collapse covers all of them, not only the obvious one.
            return Results.Redirect(codeStep);
        }

        // #5520 — the THIRD door that signs a person in on a proved number, and it has to ask the same
        // question as the other two: guarding the sign-in door while leaving this one open is not a
        // narrower fix, it is a working bypass of it. Same CONFIRMED gate, same reason.
        var recoverySplit = await AccountPhoneConflictLookup
            .FindAsync(userManager, phoneKey, excluding: user.Id, cancellationToken)
            .ConfigureAwait(false);

        if (recoverySplit is { Confirmed: true })
        {
            ctx.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("FlowOS.Web.Account.PhoneRecovery")
                .LogWarning(
                    "Phone recovery resolved account {ResolvedAccountId} by its key, but account "
                    + "{OtherAccountId} has confirmed that number too. Refusing (#5520)",
                    user.Id,
                    recoverySplit.AccountId);

            return Results.Redirect(codeStep);
        }

        CodeStepPhoneCookie.Clear(ctx, CodeStepPhoneCookie.Recovery);
        await signInManager.SignInAsync(user, isPersistent: false);
        return Results.Redirect(SanitizeReturnUrl(returnUrl));
    }

    /// The single user-facing outcome of a refused recovery code. Named once so the collapse described
    /// in <see cref="HandleForgotPasswordPhoneConfirm"/> cannot be half-undone later by someone adding a
    /// second, more specific code to one branch.
    private const string RecoveryCodeInvalid = "recovery_code_invalid";

    private static string? ReadRecoveryReturnUrl(HttpContext ctx) =>
        ctx.Request.HasFormContentType ? ctx.Request.Form["ReturnUrl"].ToString() : null;

    private static string ForgotPasswordPhoneStepUrl(string? returnUrl, string? error = null)
        => ForgotPasswordRecoveryUrl(returnUrl, error, phase: null);

    // #11917 — no number in the address: it rides the sealed cookie the send stored (CodeStepPhoneCookie).
    private static string ForgotPasswordCodeStepUrl(string? returnUrl, string? error = null)
        => ForgotPasswordRecoveryUrl(returnUrl, error, phase: "code");

    private static string ForgotPasswordRecoveryUrl(string? returnUrl, string? error, string? phase)
    {
        var url = "/account/forgot-password?method=phone";
        if (!string.IsNullOrWhiteSpace(phase))
            url += $"&phase={Uri.EscapeDataString(phase)}";
        if (!string.IsNullOrWhiteSpace(error))
            url += $"&error={Uri.EscapeDataString(error)}";
        if (!string.IsNullOrWhiteSpace(returnUrl))
            url += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        return url;
    }

    // #5191 — an UNCONFIRMED address is a claim, not a proof, and it must not be enough to be let into
    // the account that made it. Every external-login path that finds an account BY EMAIL passes through
    // here before it links or signs anything in.
    //
    // Owner ruling 2026-09-06 (option 2 of the three on the issue): link by an unconfirmed address is not
    // forbidden outright — being let IN is. So this refuses the sign-in, sends the address a confirmation
    // link, and leaves the account exactly as it was: NO external login is attached. Linking first and
    // withholding only the sign-in would leave a stranger's provider identity permanently attached to the
    // account — a standing way back in, granted by the very request we are refusing.
    //
    // The residual this does NOT close, stated because it is the owner's to weigh and is invisible from
    // the code: the person arriving from Google has already had that address verified BY GOOGLE, so an
    // email round-trip proves nothing they had not already proven. It defends the typo case (someone
    // mistyped an address they do not own) and it does NOT defend the prepared-account case (an attacker
    // registers the victim's address unconfirmed and waits, so the victim confirms their own address and
    // is handed an account the attacker built). Closing that one means not linking to an unproven account
    // at all — option 1 or 3 on the issue.
    //
    // Mail failure is deliberately not surfaced and does not change the answer: the refusal stands either
    // way, and the person can ask for the letter again from the sign-in page. Reporting the send would
    // also turn this door into an oracle for which addresses exist unconfirmed.
    //
    // #5249 — the send is deferred here too, and the reason is NOT the one the other two doors have.
    // This door is not an enumeration oracle and was not measured to be one: it says `email_not_confirmed`
    // in its own URL, so the unconfirmed case is already distinguishable from the answer itself and the
    // timing discloses nothing a reader cannot simply see. What deferring buys here is the other half of
    // the same fact — an SMTP round-trip sat in the middle of an interactive sign-in, holding a person at
    // a redirect for the outcome of a letter this response neither reports nor acts on.
    private static IResult? RefuseSignInToAnUnprovenAddress(
        FlowOSUser userByEmail,
        IDeferredWork deferredWork,
        HttpRequest request,
        IConfiguration configuration,
        string? returnUrl)
    {
        if (userByEmail.EmailConfirmed)
            return null;

        // Read off the request and off this scope's user while both still exist; the work runs when
        // neither does. The user is re-read by id inside the work's own scope for the same reason.
        var baseUrl = ResolveAccountBaseUrl(request, configuration);
        var userId = userByEmail.Id;
        var culture = CultureInfo.CurrentUICulture.Name;

        deferredWork.Enqueue("account.email_confirmation_mail", async (services, ct) =>
        {
            using var rendering = NotificationCulture.Render(culture);

            var users = services.GetRequiredService<UserManager<FlowOSUser>>();
            var deferredUser = await users.FindByIdAsync(userId.ToString());
            if (deferredUser is null)
                return;

            var token = await users.GenerateEmailConfirmationTokenAsync(deferredUser);
            await services.GetRequiredService<IEmailConfirmationMailer>().SendAsync(
                deferredUser.Email!, deferredUser.Id.ToString(), token, baseUrl, ct);
        });

        return Results.Redirect(BuildSignInUrl(returnUrl, "email_not_confirmed"));
    }

    // Same shape as the Telegram webhook base URL (TelegramAdminEndpoints): configuration wins, the request
    // is the fallback. It matters more here than there — a reset link is followed by a person, not a server,
    // so behind a proxy that rewrites Host the configured value is the only one that reaches them.
    private static string ResolveAccountBaseUrl(HttpRequest request, IConfiguration configuration) =>
        FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, request);

    // #2649 — CHANGE **OR SET**. A person who signed in with Google has no password at all, so "change" is a
    // question they cannot answer: there is nothing to type into «current». Identity's own API says as much —
    // AddPasswordAsync for someone without one, ChangePasswordAsync for someone with. Offering only the second
    // would leave every social-signup user unable to ever have a password, which is the same defect one layer
    // down: a door that exists and does not open for the people who need it.
    private static async Task<IResult> HandleChangePassword(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IOtherSessionsRevoker otherSessions,
        [Microsoft.AspNetCore.Mvc.FromForm] ChangePasswordRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        // DEC-158 (#6913) — a form that carries no confirmation (SecureYourAccount: the eye toggle shows the typed
        // value) skips the comparison; one that carries it (Settings → Security) is still held to it.
        if (string.IsNullOrWhiteSpace(request.NewPassword)
            || (request.ConfirmPassword is not null && request.NewPassword != request.ConfirmPassword))
            return Results.Redirect($"{Back}&error=password_mismatch");

        var hasPassword = await userManager.HasPasswordAsync(user);

        var result = hasPassword
            ? await userManager.ChangePasswordAsync(user, request.CurrentPassword ?? string.Empty, request.NewPassword)
            : await userManager.AddPasswordAsync(user, request.NewPassword);

        if (!result.Succeeded)
        {
            // Identity's own words, not an invented message: "password too short" and "wrong current password"
            // are different problems and a person can only act on the one they actually have.
            var reason = string.Join(" ", result.Errors.Select(e => e.Description));
            return Results.Redirect($"{Back}&error={Uri.EscapeDataString(reason)}");
        }

        // The security stamp changed, so every OTHER session is now invalid — which is the point of changing a
        // password. Refresh this one, or the person who just secured their account would be signed out of it.
        await signInManager.RefreshSignInAsync(user);
        await otherSessions.RevokeAsync(user.Id, ct);

        return Results.Redirect($"{Back}&ok=password");
    }

    // DEC-295 item 2 (#7539): the stamp rotation signs the other cookie sessions out within the validation interval
    // (Program.cs — a request, not Identity's 30 minutes); this session is re-issued; the refresh tokens of other
    // clients are revoked, which the stamp alone does not reach. No list of sessions, no geolocation (deferred).
    private static async Task<IResult> HandleSignOutOthers(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IOtherSessionsRevoker otherSessions,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        await userManager.UpdateSecurityStampAsync(user);
        await signInManager.RefreshSignInAsync(user);
        await otherSessions.RevokeAsync(user.Id, ct);

        return Results.Redirect("/settings?active=security&ok=signed_out_others");
    }

    // #5015 — a live support case: a host registered with a mistyped address, the confirmation letter was
    // delivered correctly to an address she does not read, and there was no way for her or for anyone to
    // correct it. Brevo's log proved the send worked; the missing thing was this door.
    //
    // Native POST, not an instant-apply row like display name and phone, and for exactly Password's reason
    // rather than by analogy: SetEmailAsync bumps the SecurityStamp, so RefreshSignInAsync is required to
    // keep THIS session alive, and re-issuing the auth cookie is a Set-Cookie write a Blazor circuit cannot
    // reliably perform past the handshake.
    private static async Task<IResult> HandleChangeEmail(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IEmailConfirmationMailer confirmationMailer,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        SendPhoneVerificationCodeHandler sendHandler,
        IDataProtectionProvider dataProtection,
        IEmailAddCodeMailer addCodeMailer,
        TimeProvider clock,
        [Microsoft.AspNetCore.Mvc.FromForm] ChangeEmailRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        var email = request.Email?.Trim();
        if (string.IsNullOrWhiteSpace(email))
            return Results.Redirect($"{Back}&error=email_required");

        // Not a no-op worth hiding: submitting the address you already have would otherwise clear
        // EmailConfirmed and put the person back behind the #4787 booking gate for pressing Save.
        // An address that was never confirmed has no standing to lose, so a Telegram-keyed account may ask for a code to the address it already typed (ruling B).
        if (string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase) && !AddsEmailByLetter(user))
            return Results.Redirect($"{Back}&error=email_unchanged");

        // DEC-432 / owner ruling 2026-12-04 (C, #12166) — an e-mail that IS the account key is its primary way and is fixed at birth:
        // writing a new address would leave the key on the old one and fail the confirmed-key gate. Refused before any code is sent.
        if (user.KeyKind == AccountKeyKind.Email)
            return Results.Redirect($"{Back}&error=email_is_key");

        // RE-AUTHENTICATION: the password, or — for an account with NO password — a code in SMS to the account's own confirmed
        // number (#8379, DEC-378). An account with neither cannot change its address here at all (owner ruling 2026-10-23, #8377 — it
        // REVERSES the #5154 waiver, which let such an account through unchallenged so that a social-signup or Telegram-only account
        // was not locked out of its own address). The reason it is reversed: the address is the reserve authenticator (DEC-120) — the
        // way back in when the phone itself, not just the Telegram binding, is lost — and a session an attacker merely holds could take
        // it over with nothing to stop them. The rule is held HERE, not in the sheet: a field the interface hides is not a defence.
        var hasPassword = await userManager.HasPasswordAsync(user);

        // DEC-432 ruling B (owner, 2026-12-04, #12166) — a Telegram-keyed account with no password and no confirmed address ADDS one by a
        // code in a letter to the new address: no SMS, no number, no password first. Narrower than «no password» on purpose: an address
        // already confirmed is the reserve authenticator above, and replacing it stays behind the SMS code or the password.
        if (!hasPassword && AddsEmailByLetter(user))
            return await StartEmailAddByLetterAsync(ctx, userManager, addCodeMailer, dataProtection, clock, user, email, ct);

        if (!hasPassword)
            return await StartEmailChangeByCodeAsync(ctx, userManager, sendHandler, dataProtection, user, email, ct);

        // Read straight from the form rather than as a record parameter, for the reason #2168 records at
        // HandleRegister above: the form mapper does not honour a C# optional-parameter default, so a
        // nullable positional on the request record makes the field MANDATORY and answers a bare 400 error page,
        // not a message about a password.
        var currentPassword = ctx.Request.HasFormContentType
            ? ctx.Request.Form["CurrentPassword"].ToString()
            : string.Empty;

        // #5063 — CheckPasswordSignInAsync rather than the plain CheckPasswordAsync: the latter never touches
        // Identity's own lockout (PlatformInfrastructureExtensions, 5 attempts / 15 minutes). Wiring the guess through
        // the SAME lockout HandleLogin relies on means a guessing burst is braked by the product's one existing policy;
        // it does NOT sign the caller in (unlike PasswordSignInAsync), it only records/checks the attempt.
        var passwordCheck = await signInManager.CheckPasswordSignInAsync(user, currentPassword, lockoutOnFailure: true);
        if (passwordCheck.IsLockedOut)
            return Results.Redirect($"{Back}&error=account_locked_out");
        if (!passwordCheck.Succeeded)
            return Results.Redirect($"{Back}&error=password_incorrect");

        return await ApplyEmailChangeAsync(ctx, userManager, signInManager, confirmationMailer, configuration, loggerFactory, user, email, ct);
    }

    // The write both doors end in: the password path straight away, the code path once its code is redeemed (#8379).
    private static async Task<IResult> ApplyEmailChangeAsync(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IEmailConfirmationMailer confirmationMailer,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        FlowOSUser user,
        string email,
        CancellationToken ct,
        bool provenByLetterCode = false)
    {
        const string Back = "/settings?active=security";

        // #5135 — UserName does NOT move with Email. It used to, and had to, while CreatePlatformUser set
        // UserName = email at registration; writing Email alone would then have left the person signing in
        // with the address they just replaced. Since DEC-116/DEC-117 the account key is the phone, and
        // UserName carries it — so moving the address into it would destroy the key and leave the person
        // unable to sign in by either, the very failure the old rule existed to prevent, now caused by that
        // same rule. HandleLogin needed no change: PasswordSignInAsync resolves by user name and now simply
        // resolves a phone. Committed by ONE UpdateAsync, which normalizes the address and runs the
        // UserValidator (unique user name always — the key, untouched here; email uniqueness is the
        // explicit check above, since RequireUniqueEmail is off).
        //
        // Duplicate address is now OUR check, and it has to be: `RequireUniqueEmail` is off (it makes an
        // optional email impossible — see PlatformInfrastructureExtensions), so Identity's validator no
        // longer raises `DuplicateEmail` at all. Without this the write would reach the filtered unique
        // index in the database and surface as a DbUpdateException — a 500 where the person should read
        // «Ця пошта вже зайнята».
        // The write both doors end in holds the same rule as the door (C, #12166): a key is never rewritten here.
        if (user.KeyKind == AccountKeyKind.Email)
            return Results.Redirect($"{Back}&error=email_is_key");

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null && existing.Id != user.Id)
            return Results.Redirect($"{Back}&error=email_taken");

        var previousEmail = user.Email;
        var previousEmailConfirmed = user.EmailConfirmed;

        user.Email = email;

        // Mirrors SetEmailAsync's own clear, and the phone row's clear-on-edit (#4788): an address the
        // person merely typed has not been proven, and must not inherit the standing of the one it replaced. A code that came in a
        // letter TO this address (DEC-432 ruling B) is that proof, so that door writes it confirmed and sends no link.
        user.EmailConfirmed = provenByLetterCode;

        var result = await userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            // Restore the instance before returning. It is tracked by the request-scoped DbContext this
            // endpoint resolved the user from — not a circuit's, this is a minimal-API handler — so the
            // rejected values would otherwise sit on a tracked entity for the rest of the request.
            //
            // #5210 — EmailConfirmed must be restored alongside Email. Leaving it false would demote the
            // PREVIOUS, already-confirmed address to unconfirmed even though the change that supposedly
            // caused that never took effect.
            //
            // #5207 — UserName is NOT restored here any more, because nothing above assigns it: since
            // #5135 the key is the phone and changing the email does not touch it. The line that restored
            // it was left in place by #5138 as dead code with its own allowlist entry in
            // AccountKeyImmutableOutsideCreationGuardTests; deleting it is what that entry was waiting for.
            user.Email = previousEmail;
            user.EmailConfirmed = previousEmailConfirmed;

            return Results.Redirect($"{Back}&error={ClassifyEmailFailure(result)}");
        }

        // UpdateAsync does NOT bump the stamp — only the Set*Async helpers do. Bumping it here is what
        // signs out every OTHER session holding a cookie minted for the old address.
        await userManager.UpdateSecurityStampAsync(user);
        await signInManager.RefreshSignInAsync(user);

        if (provenByLetterCode)
            return Results.Redirect($"{Back}&ok=email_added");

        // Best-effort, exactly as at registration: the address is already changed and the account is real,
        // so an unconfigured or refused send must not fail the change. EmailConfirmationMailer logs at
        // Error on both paths, so an operator sees it even though the person is told the change succeeded.
        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var sent = await confirmationMailer.SendAsync(
            email, user.Id.ToString(), token, ResolveAccountBaseUrl(ctx.Request, configuration), ct);

        if (!sent)
        {
            loggerFactory.CreateLogger(typeof(AccountEndpoints)).LogError(
                "Account {UserId} changed its email to {Email}, but the confirmation letter could not be " +
                "sent. The address IS changed and the account is signed in; the person is now behind the " +
                "#4787 booking gate with no letter to escape it — they can resend from Security settings.",
                user.Id, EmailMask.Mask(email));
        }

        return Results.Redirect($"{Back}&ok=email");
    }

    private const string PendingAccountEmailChangeCookie = "flowos_pending_email_change";

    private static void ClearPendingAccountEmailChange(HttpContext ctx) =>
        ctx.Response.Cookies.Delete(PendingAccountEmailChangeCookie, new CookieOptions { Path = "/account" });

    // #8379/DEC-378 — step one for an account with no password: a code in SMS to the account's OWN confirmed number, never a typed one.
    // Refused before any SMS goes out when the address is taken or the account has no confirmed number, so no message is spent on a
    // change that cannot happen. The code is not the password check's equal in one respect: it proves the holder of the number, so it
    // asks for the number the account already proved (PhoneNumberConfirmed), not whichever it merely claims.
    private static async Task<IResult> StartEmailChangeByCodeAsync(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SendPhoneVerificationCodeHandler sendHandler,
        IDataProtectionProvider dataProtection,
        FlowOSUser user,
        string email,
        CancellationToken ct)
    {
        const string Back = "/settings?active=security";

        if (!user.PhoneNumberConfirmed || !AccountPhoneKey.TryCreate(user.PhoneNumber, out var phoneKey))
            return Results.Redirect($"{Back}&error=email_password_required");

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null && existing.Id != user.Id)
            return Results.Redirect($"{Back}&error=email_taken");

        try
        {
            await sendHandler.HandleAsync(
                new SendPhoneVerificationCodeCommand(phoneKey.Value, PhoneOtpPurpose.AccountEmailChange), ct);
        }
        catch (InvalidOperationException ex)
        {
            // No code went out, so the person stays on the address step (no phase=email-code) with their own error code: the otp_* ones
            // open the number sheet.
            var failure = ex.Message == "auth.sms_provider_not_configured" ? "email_code_unavailable" : "email_code_send_failed";
            return Results.Redirect($"{Back}&error={failure}");
        }

        ctx.Response.Cookies.Append(
            PendingAccountEmailChangeCookie,
            PendingAccountEmailChange.Protect(dataProtection, new PendingAccountEmailChange(user.Id, email)),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromMinutes(15),
                Path = "/account",
            });

        return Results.Redirect($"{Back}&phase=email-code");
    }

    // DEC-432 ruling B (#12166) — the account this door serves: keyed by Telegram, no confirmed address yet. Held at every step (send,
    // resend, confirm), so an account that gained a password or a confirmed address in between falls back to the ordinary doors.
    private static bool AddsEmailByLetter(FlowOSUser user) =>
        user.KeyKind == AccountKeyKind.Telegram && !user.EmailConfirmed;

    // The code is Identity's e-mail token (TOTP over the security stamp, AddDefaultTokenProviders), bound to the address it went to: a code
    // sent to one address does not confirm another. No table: a stamp change (any sign-in way or password changed) voids it.
    private static string EmailAddCodePurpose(UserManager<FlowOSUser> userManager, string email) =>
        $"FlowOS.Account.EmailAdd:{userManager.NormalizeEmail(email)}";

    private const string EmailLetterCodePhase = "email-letter-code";

    // DEC-432 ruling B — step one: the address is checked, the code goes in a letter to it, and the sheet turns to its code step.
    private static async Task<IResult> StartEmailAddByLetterAsync(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IEmailAddCodeMailer mailer,
        IDataProtectionProvider dataProtection,
        TimeProvider clock,
        FlowOSUser user,
        string email,
        CancellationToken ct)
    {
        const string Back = "/settings?active=security";

        var existing = await userManager.FindByEmailAsync(email);
        if (existing is not null && existing.Id != user.Id)
            return Results.Redirect($"{Back}&error=email_taken");

        var code = await userManager.GenerateUserTokenAsync(user, TokenOptions.DefaultEmailProvider, EmailAddCodePurpose(userManager, email));
        if (!await mailer.SendAsync(email, code, ct))
            return Results.Redirect($"{Back}&error=email_code_send_failed");

        ctx.Response.Cookies.Append(
            PendingAccountEmailChangeCookie,
            PendingAccountEmailChange.Protect(dataProtection, new PendingAccountEmailChange(user.Id, email)),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromMinutes(15),
                Path = "/account",
            });
        CodeStepEmailCookie.Store(ctx, dataProtection, email, clock.GetUtcNow());

        return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}");
    }

    // DEC-432 ruling B — «Надіслати ще раз»: the same address from the sealed step, never from a form. Too soon after the last letter sends
    // nothing and returns to the code step, whose countdown says how long is left.
    private static async Task<IResult> HandleChangeEmailResendCode(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IEmailAddCodeMailer mailer,
        IDataProtectionProvider dataProtection,
        TimeProvider clock,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        var pending = PendingAccountEmailChange.Unprotect(dataProtection, ctx.Request.Cookies[PendingAccountEmailChangeCookie]);
        var step = CodeStepEmailCookie.Read(ctx, dataProtection);
        if (pending is null || pending.ActorId != user.Id || step is null
            || !string.Equals(step.Email, pending.Email, StringComparison.OrdinalIgnoreCase)
            || !AddsEmailByLetter(user) || await userManager.HasPasswordAsync(user))
        {
            ClearPendingAccountEmailChange(ctx);
            CodeStepEmailCookie.Clear(ctx);
            return Results.Redirect($"{Back}&error=email_change_session_expired");
        }

        if (clock.GetUtcNow() - step.SentAt < CodeStepEmailCookie.ResendAfter)
            return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}");

        var code = await userManager.GenerateUserTokenAsync(
            user, TokenOptions.DefaultEmailProvider, EmailAddCodePurpose(userManager, pending.Email));
        if (!await mailer.SendAsync(pending.Email, code, ct))
            return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}&error=email_code_send_failed");

        CodeStepEmailCookie.Store(ctx, dataProtection, pending.Email, clock.GetUtcNow());
        return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}");
    }

    // #8379/DEC-378 — step two: redeem the code, then the same write the password path ends in. The address comes from the sealed
    // cookie of step one, never from this form; the number the code is redeemed against is the account's own at this moment.
    private static async Task<IResult> HandleChangeEmailConfirm(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IEmailConfirmationMailer confirmationMailer,
        IConfiguration configuration,
        ILoggerFactory loggerFactory,
        RedeemAccountEmailChangeCodeHandler redeemHandler,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] ChangePhoneNumberConfirmRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        var pending = PendingAccountEmailChange.Unprotect(
            dataProtection, ctx.Request.Cookies[PendingAccountEmailChangeCookie]);

        if (pending is null || pending.ActorId != user.Id)
        {
            ClearPendingAccountEmailChange(ctx);
            CodeStepEmailCookie.Clear(ctx);
            return Results.Redirect($"{Back}&error=email_change_session_expired");
        }

        // DEC-432 ruling B — the code came in a letter to the address itself: it is checked against THAT address, and the write marks it confirmed.
        if (AddsEmailByLetter(user) && !await userManager.HasPasswordAsync(user))
        {
            if (string.IsNullOrWhiteSpace(request.Code))
                return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}&error=otp_code_required");

            var valid = await userManager.VerifyUserTokenAsync(
                user, TokenOptions.DefaultEmailProvider, EmailAddCodePurpose(userManager, pending.Email), request.Code.Trim());
            if (!valid)
                return Results.Redirect($"{Back}&phase={EmailLetterCodePhase}&error=otp_incorrect");

            ClearPendingAccountEmailChange(ctx);
            CodeStepEmailCookie.Clear(ctx);

            return await ApplyEmailChangeAsync(
                ctx, userManager, signInManager, confirmationMailer, configuration, loggerFactory, user, pending.Email, ct,
                provenByLetterCode: true);
        }

        if (!user.PhoneNumberConfirmed || string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            ClearPendingAccountEmailChange(ctx);
            return Results.Redirect($"{Back}&error=email_password_required");
        }

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect($"{Back}&phase=email-code&error=otp_code_required");

        try
        {
            await redeemHandler.HandleAsync(new RedeemAccountEmailChangeCodeCommand(user.PhoneNumber, request.Code), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect($"{Back}&phase=email-code&error={MapOtpErrorCode(ex.Message)}");
        }

        // The code is spent — the pending payload has done its job and must not outlive it.
        ClearPendingAccountEmailChange(ctx);

        return await ApplyEmailChangeAsync(
            ctx, userManager, signInManager, confirmationMailer, configuration, loggerFactory, user, pending.Email, ct);
    }

    // #5015 — the dedicated resend the verify-email page's own spec had flagged as missing since it was
    // written: its Failed state sent people to /account/forgot-password, which resets a password nobody
    // asked to reset and works only by accident (the reset letter goes to the same unverified address).
    //
    // AUTHENTICATED on purpose. An anonymous resend must take an address as input, which makes it an
    // account-enumeration oracle and a way to send mail to a stranger from FlowOS's own domain. The
    // ordinary case does not need it: HandleRegister signs the person in the moment the account exists, so
    // whoever clicked an expired link is still authenticated in that browser.
    private static async Task<IResult> HandleResendConfirmation(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IEmailConfirmationMailer confirmationMailer,
        IConfiguration configuration,
        IDataProtectionProvider dataProtection,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // #7537 — asked from the «Перевірте пошту» screen (it posts back=check-mail): the answer is that screen again,
        // with the address and the 60 s the server keeps for it, instead of the settings page.
        var fromCheckMail = ctx.Request.HasFormContentType && ctx.Request.Form["back"] == MailCheckBack;
        const string CheckMailScreen = "/account/verify-email";

        const string Back = "/settings?active=security";

        if (user.EmailConfirmed)
            return Results.Redirect($"{Back}&info=already_confirmed");

        if (fromCheckMail
            && MailCheckClock.Read(ctx, dataProtection) is { } pending
            && pending.SecondsUntilResend((ctx.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow()) > 0)
        {
            // Too early: answered like a send, so the screen only shows its (still running) countdown.
            return Results.Redirect(CheckMailScreen);
        }

        var token = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var sent = await confirmationMailer.SendAsync(
            user.Email!, user.Id.ToString(), token, ResolveAccountBaseUrl(ctx.Request, configuration), ct);

        // Unlike the change above, sending IS the whole act here — there is nothing else this request did,
        // so a failed send is reported as a failure rather than swallowed behind a success message.
        if (fromCheckMail && sent)
        {
            MailCheckClock.Stamp(ctx, dataProtection, user.Email);
            return Results.Redirect(CheckMailScreen);
        }

        return Results.Redirect(sent ? $"{Back}&ok=confirmation_sent" : $"{Back}&error=confirmation_send_failed");
    }

    /// The hidden field the «Перевірте пошту» screen's resend posts to name its way back (#7537).
    internal const string MailCheckBack = "check-mail";

    // Identity's error codes, not its English prose: the person can act on "this address is taken" and on
    // "this address is malformed", and on nothing else the validator might say.
    private static string ClassifyEmailFailure(IdentityResult result) =>
        result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")
            ? "email_taken"
            : "email_invalid";

    // #3918 — the two renames must be independent, which they are only if each catch filter covers every
    // "this facet is absent" code its own aggregate can raise. A code missing from a filter does not merely
    // degrade that facet: it escapes and the LATER facet is never attempted. That is the whole bug — the
    // practitioner filter listed only profile_not_found, so an actor whose practitioner profile had been
    // Deleted could not rename their student half either, and got an error instead of a renamed profile.
    internal static async Task<bool> RenameFacetsAsync(Func<Task> renamePractitioner, Func<Task> renameStudent)
    {
        var updatedAny = false;

        try
        {
            await renamePractitioner().ConfigureAwait(false);
            updatedAny = true;
        }
        catch (InvalidOperationException ex) when (PractitionerHasNothingToRename(ex.Message)) { }

        try
        {
            await renameStudent().ConfigureAwait(false);
            updatedAny = true;
        }
        catch (InvalidOperationException ex) when (StudentHasNothingToRename(ex.Message)) { }

        return updatedAny;
    }

    // A facet that is gone is a facet with nothing to rename — the same case as one that never existed,
    // not a failure. Keep these aligned with what each aggregate's SetDisplayName can throw for an
    // absent-or-gone profile; anything else (display_name_required, a persistence fault) is a real error
    // and must still surface.
    internal static bool PractitionerHasNothingToRename(string messageKey)
        => messageKey is DomainErrorCodes.Practitioner.ProfileNotFound
            or DomainErrorCodes.Practitioner.ProfileDeleted;

    // StudentProfile has no deleted state and its SetDisplayName carries no status guard, so a missing
    // profile is the only absent case today. A too-long name is deliberately NOT here: it is a real
    // refusal the person can act on, not an absent facet, and must surface (#5217).
    internal static bool StudentHasNothingToRename(string messageKey)
        => messageKey is DomainErrorCodes.Student.ProfileNotFound;

    // #5408/DEC-126 — phase one of the account-key phone change: proves password ownership, sends the
    // OTP to the NEW number, and seals the pending-cookie that is the ONLY thing that lets confirm run
    // without asking for the password a second time (PendingAccountKeyPhoneChange's own doc comment
    // explains why that is still safe).
    private static async Task<IResult> HandleChangePhoneNumberStart(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SendPhoneVerificationCodeHandler sendHandler,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] ChangePhoneNumberRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        var raw = request.NewPhoneNumber?.Trim();
        if (string.IsNullOrWhiteSpace(raw))
            return Results.Redirect($"{Back}&error=phone_number_required");

        if (!AccountPhoneKey.TryCreate(raw, out var phoneKey))
            return Results.Redirect($"{Back}&error=phone_number_invalid");

        // #5523, found in review (Zenbook) — compares against UserName and MUST keep comparing against
        // UserName, never PhoneNumber. This is the one thing that makes #5523's whole path reachable: a
        // pre-#5135 legacy account's PhoneNumber already EQUALS the number it is trying to adopt (that
        // is the entire scenario), so widening this to PhoneNumber would read that as "unchanged" and
        // silently close the only self-service way out of `phone_held_by_another_sign_in` — the natural-
        // looking edit is the wrong one. AccountKeyPhoneChangeEndpointTests' adoption test is the only
        // thing guarding this today.
        if (string.Equals(phoneKey.Value, user.UserName, StringComparison.Ordinal))
            return Results.Redirect($"{Back}&error=phone_number_unchanged");

        // Refused BEFORE any SMS goes out, not only at confirm time (found in review, #5408). Without
        // this, an authenticated caller could type ANY real phone number here — a stranger's, entered
        // as a nuisance or a social-engineering pretext — and the door would text that person a
        // genuine FlowOS code, only refusing the write later at confirm. The eventual write already
        // refuses a taken number (AccountKeyPhoneChangeService), so this adds no new information this
        // authenticated caller couldn't otherwise learn one step later; it only stops the SMS spend.
        if (await userManager.FindByNameAsync(phoneKey.Value) is not null)
            return Results.Redirect($"{Back}&error=phone_number_taken");

        // #5523, found in review (Zenbook) — the check above only sees accounts KEYED by the number.
        // AccountKeyPhoneChangeService's own guard is the same one: NormalizedUserName uniqueness,
        // nothing more. Neither asks the question AccountPhoneConflictLookup exists to answer — is this
        // number CONFIRMED on some account that isn't keyed by it, e.g. via ActorPhoneVerification's
        // Telegram-vouched confirm, which writes PhoneNumber/PhoneNumberConfirmed without ever moving
        // UserName. Without this, the write door is the one path that can MANUFACTURE the split #5520's
        // sign-in guard refuses rather than merely encounter it: this caller proves the number by OTP,
        // takes it as their own key, and every door — including this caller's — now resolves two
        // confirmed holders and refuses both (phone_split_across_accounts). Gated on CONFIRMED for the
        // same reason the sign-in doors are: a mere claim must not block a legitimate migration, or
        // anyone could freeze this door by typing someone else's number into an unrelated form first.
        var confirmedElsewhere = await AccountPhoneConflictLookup
            .FindAsync(userManager, phoneKey, excluding: user.Id, ct)
            .ConfigureAwait(false);

        if (confirmedElsewhere is { Confirmed: true })
            return Results.Redirect($"{Back}&error=phone_confirmed_by_another_account");

        // Re-authentication (DEC-126 ruling 3) — read straight from the form, not a record parameter,
        // for the same reason HandleChangeEmail does: the form mapper would make a nullable positional
        // MANDATORY, which is exactly wrong for the passwordless waiver below.
        var currentPassword = ctx.Request.HasFormContentType
            ? ctx.Request.Form["CurrentPassword"].ToString()
            : string.Empty;

        if (await userManager.HasPasswordAsync(user) &&
            !await userManager.CheckPasswordAsync(user, currentPassword))
        {
            // Its own code, not the email row's "password_incorrect" — that copy specifically names
            // email ("changing your email needs it"), which is inaccurate here: DEC-116 made the PHONE
            // the sign-in identifier, not email.
            return Results.Redirect($"{Back}&error=phone_password_incorrect");
        }

        try
        {
            // HandleAsync, not IssueAsync+SendIssuedAsync (found in review, #5408): HandleAsync checks
            // ISmsSender.IsConfigured BEFORE minting a code, matching every other single-channel caller
            // in this file. This flow never needs the issue/send split — that exists for callers
            // choosing between Telegram and SMS delivery of the SAME code, which this door never does.
            // TurboSMS is unconfigured on every stand today (flowos-ops#1866), so the split would have
            // minted and persisted a row, and spent a rate-limit permit, before failing on every call.
            await sendHandler.HandleAsync(
                new SendPhoneVerificationCodeCommand(phoneKey.Value, PhoneOtpPurpose.AccountKeyPhoneChange), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect($"{Back}&error={MapOtpErrorCode(ex.Message)}");
        }

        ctx.Response.Cookies.Append(
            PendingAccountKeyPhoneChangeCookie,
            PendingAccountKeyPhoneChange.Protect(dataProtection, new PendingAccountKeyPhoneChange(user.Id, phoneKey.Value)),
            new CookieOptions
            {
                HttpOnly = true,
                Secure = ctx.Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                MaxAge = TimeSpan.FromMinutes(15),
                Path = "/account",
            });

        CodeStepPhoneCookie.Store(ctx, dataProtection, CodeStepPhoneCookie.PhoneChange, phoneKey.Value);
        return Results.Redirect($"{Back}&phase=code");
    }

    // #5408/DEC-126 — phase two: redeem the OTP and move the account key. The pending cookie is what
    // proves phase one's password check already ran for THIS number in THIS browser; there is
    // deliberately no second password field here (see PendingAccountKeyPhoneChange's doc comment).
    private static async Task<IResult> HandleChangePhoneNumberConfirm(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        ChangeAccountKeyPhoneConfirmHandler confirmHandler,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] ChangePhoneNumberConfirmRequest request,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        const string Back = "/settings?active=security";

        var pending = PendingAccountKeyPhoneChange.Unprotect(
            dataProtection, ctx.Request.Cookies[PendingAccountKeyPhoneChangeCookie]);

        // Absent, tampered, expired, or minted for a DIFFERENT signed-in account (a leftover cookie on a
        // shared browser) — none of these are partially trustable, so the change starts over rather than
        // guessing which number or whose password check it belongs to.
        if (pending is null || pending.ActorId != user.Id)
        {
            ClearPendingAccountKeyPhoneChange(ctx);
            return Results.Redirect($"{Back}&error=phone_change_session_expired");
        }

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect($"{Back}&phase=code&error=otp_code_required");

        AccountKeyPhoneChangeResult result;
        try
        {
            result = await confirmHandler.HandleAsync(
                new ChangeAccountKeyPhoneConfirmCommand(user.Id, pending.PhoneKey, request.Code), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(
                $"{Back}&phase=code&error={MapOtpErrorCode(ex.Message)}");
        }

        // The code is spent (or the account key already moved on a success path) — the pending payload
        // has done its job either way and must not outlive it.
        ClearPendingAccountKeyPhoneChange(ctx);

        if (result == AccountKeyPhoneChangeResult.PhoneAlreadyTaken)
            return Results.Redirect($"{Back}&error=phone_number_taken");

        // #5532 — distinct from phone_number_taken: the remedy here is a merge, not a retry with a
        // different number (the same code HandleChangePhoneNumberStart already redirects with for the
        // SEND-time version of this same conflict).
        if (result == AccountKeyPhoneChangeResult.PhoneConfirmedElsewhere)
            return Results.Redirect($"{Back}&error=phone_confirmed_by_another_account");

        if (result != AccountKeyPhoneChangeResult.Succeeded)
            return Results.Redirect($"{Back}&error=phone_number_change_failed");

        // SetUserNameAsync already bumped the security stamp (see AccountKeyPhoneChangeService) — this
        // re-issues THIS browser's auth cookie, or the person who just moved their own key would be
        // signed out of the session they moved it from.
        await signInManager.RefreshSignInAsync(user);

        return Results.Redirect($"{Back}&ok=phone_number_changed");
    }

    private const string PendingAccountKeyPhoneChangeCookie = "flowos_pending_phone_change";

    private static void ClearPendingAccountKeyPhoneChange(HttpContext ctx)
    {
        ctx.Response.Cookies.Delete(PendingAccountKeyPhoneChangeCookie, new CookieOptions { Path = "/account" });
        CodeStepPhoneCookie.Clear(ctx, CodeStepPhoneCookie.PhoneChange);
    }

    private static async Task<IResult> HandleResetPassword(
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IdentityTokenDiagnosis tokenDiagnosis,
        IOtherSessionsRevoker otherSessions,
        [Microsoft.AspNetCore.Mvc.FromForm] ResetPasswordRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Token) ||
            string.IsNullOrWhiteSpace(request.Password))
            return Results.Redirect("/account/reset-password?error=missing");

        // DEC-158 (#6913) — the reset form no longer asks the password twice (the eye toggle shows what was typed);
        // a confirmation that IS sent, by a stale tab, is still compared.
        if (request.ConfirmPassword is not null && request.Password != request.ConfirmPassword)
            return Results.Redirect(
                $"/account/reset-password?email={Uri.EscapeDataString(request.Email)}&token={Uri.EscapeDataString(request.Token)}&error=mismatch");

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null)
            return Results.Redirect("/account/reset-password?error=failed");

        var result = await userManager.ResetPasswordAsync(user, request.Token, request.Password);
        if (!result.Succeeded)
        {
            // D32-K9 (#7531): a link that is spent or out of term is the «Посилання застаріло» screen with its reason; any
            // other refusal (a weak password, an unreadable token) keeps the form and its error as before.
            var fate = tokenDiagnosis.Diagnose(user, UserManager<FlowOSUser>.ResetPasswordTokenPurpose, request.Token);
            if (fate is IdentityTokenFate.Expired or IdentityTokenFate.Used)
                return Results.Redirect($"/account/reset-password?error={fate.ToString().ToLowerInvariant()}");
        }

        if (!result.Succeeded)
            return Results.Redirect(
                $"/account/reset-password?email={Uri.EscapeDataString(request.Email)}&token={Uri.EscapeDataString(request.Token)}&error=failed");

        // DEC-295 item 2 (#7539): a reset rotates the stamp, which the cookies notice; the refresh tokens of other clients do not.
        await otherSessions.RevokeAsync(user.Id);

        // DEC-294 item 4 (#7537, board NewPassword «Зберегти й увійти»): the person who proved the address by the link and chose the password stays signed in HERE, on the
        // device that asked; every other one was just signed out by the stamp the reset rotated. Only where an ordinary sign-in would be allowed: an operator's lock is not
        // disclosed by this door (it answers the plain «done» screen, as before), and an account that may not sign in yet is not signed in by a password change.
        if (!user.IsOperatorLocked && !await userManager.IsLockedOutAsync(user) && await signInManager.CanSignInAsync(user))
        {
            await signInManager.SignInAsync(user, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(null));
        }

        return Results.Redirect("/account/reset-password?done=true");
    }

    private static async Task<IResult> HandleVerifyEmail(
        UserManager<FlowOSUser> userManager,
        IDataProtectionProvider dataProtection,
        IdentityTokenDiagnosis tokenDiagnosis,
        string? userId,
        string? token)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(token))
            return Results.Redirect("/account/verify-email?failed=true");

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Results.Redirect("/account/verify-email?failed=true");

        // D32-K9 (#7531): the link is single-use. A confirmed address no longer takes it, and says so rather than «invalid».
        if (user.EmailConfirmed)
            return Results.Redirect("/account/verify-email?failed=true&reason=used");

        var result = await userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            var fate = tokenDiagnosis.Diagnose(user, UserManager<FlowOSUser>.ConfirmEmailTokenPurpose, token);
            return Results.Redirect(fate is IdentityTokenFate.Expired or IdentityTokenFate.Used
                ? $"/account/verify-email?failed=true&reason={fate.ToString().ToLowerInvariant()}"
                : "/account/verify-email?failed=true");
        }

        return user.Email is { Length: > 0 } address
            ? Results.Redirect(
                $"/account/verify-email?success=true&{VerifiedEmailAddress.QueryKey}={Uri.EscapeDataString(VerifiedEmailAddress.Seal(dataProtection, address))}")
            : Results.Redirect("/account/verify-email?success=true");
    }

    private static Task<IResult> HandleGoogleChallenge(
        SignInManager<FlowOSUser> signInManager,
        IAuthenticationSchemeProvider schemes,
        ISignInProviderAvailability availability,
        string? returnUrl,
        CancellationToken cancellationToken)
        => ChallengeExternalProviderAsync(
            signInManager, schemes, availability, SignInProviderKind.Google, SocialAuthSchemes.Google, "/account/google-callback", returnUrl, "google_unavailable", cancellationToken);

    private static bool KeyWithoutPhone(HttpContext ctx) =>
        ctx.RequestServices.GetService<IReleaseFlagGate>()?.IsEnabled(ReleaseFlags.AccountKeyWithoutPhone) == true;

    /// <summary>
    /// DEC-432 — a new Google or Facebook account is born from the callback itself, keyed by the address the provider
    /// vouched for, with no phone step (#4821's interstitial leaves the new-account path while the flag is on).
    /// </summary>
    /// <remarks>
    /// Reached only after the caller's <c>FindByEmailAsync</c> found nobody, so one address never becomes a second
    /// account; a key another account already holds fails <c>CreateAsync</c> on <c>NormalizedUserName</c> and is
    /// refused, never adopted. The name is the one the provider sends when it is a usable name; otherwise the account
    /// takes a placeholder and goes to the new-account name gate (DEC-121), as the phone door's account does, and the
    /// page it came for is remembered for after the gate.
    /// </remarks>
    private static async Task<IResult> BirthEmailKeyedAccountAsync(
        HttpContext ctx,
        ExternalLoginInfo info,
        string email,
        string? returnUrl,
        string failureCode,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        CancellationToken ct)
    {
        var newUser = FlowOSUser.CreateEmailKeyedUser(email, AttributionCookie.Resolve(ctx), SignInWaysReader.WayOf(info.LoginProvider));
        var createResult = await userManager.CreateAsync(newUser);
        if (!createResult.Succeeded)
            return Results.Redirect(BuildSignInUrl(returnUrl, failureCode));

        // An account whose provider login did not attach could never be signed into by that provider again: undo the birth instead of
        // leaving a key nobody reaches (review of #12172).
        if (!(await userManager.AddLoginAsync(newUser, info)).Succeeded)
        {
            await userManager.DeleteAsync(newUser);
            return Results.Redirect(BuildSignInUrl(returnUrl, failureCode));
        }

        var providerName = UsableProviderName(info.Principal.FindFirstValue(ClaimTypes.Name));
        var named = providerName is not null;
        var displayName = providerName
            ?? ctx.RequestServices.GetRequiredService<IStringLocalizer<PublicResource>>()["Account.NewAccountPlaceholderName"].Value;

        await ProvisionStudentForNewUserAsync(
            newUser,
            displayName,
            userManager,
            ctx.RequestServices.GetRequiredService<RoleManager<FlowOSRole>>(),
            ctx.RequestServices.GetRequiredService<ActivateStudentFacetHandler>(),
            ct);
        ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(newUser.Id), personsOwnRequest: true);

        RegistrationIntentCookie.MarkNewAccount(ctx);
        await signInManager.SignInAsync(newUser, isPersistent: false);

        var target = SanitizeReturnUrl(returnUrl);
        if (!named)
        {
            RegistrationReturnCookie.Remember(ctx, target);
            return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, "/settings?active=profile&gate=new-account", RegistrationIntentCookie.Read(ctx)));
        }

        // The same order as the phone-step birth: a real errand outranks the intent's first screen.
        var intent = RegistrationIntentCookie.Take(ctx);
        var intentScreen = intent is { } known ? RegistrationIntentCookie.FirstScreen(known) : null;
        var firstScreen = target == AuthenticatedHome && intentScreen is not null ? intentScreen : target;
        return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, firstScreen, intent));
    }

    private static async Task<IResult> HandleGoogleCallback(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        ITenantRepository tenantRepository,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
            return Results.Redirect(BuildSignInUrl(returnUrl, "google_failed"));

        // Sign in with existing linked account.
        var signInResult = await signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

        if (signInResult.Succeeded)
        {
            var existingUser = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (existingUser?.TenantId is { } existingTenantId)
            {
                var tenant = await tenantRepository.FindAsync(existingTenantId, cancellationToken);
                if (tenant is not null && !tenant.IsGoogleSignInEnabled)
                {
                    await signInManager.SignOutAsync();
                    return Results.Redirect(BuildSignInUrl(returnUrl, "google_disabled"));
                }
            }
            return Results.Redirect(SanitizeReturnUrl(returnUrl));
        }

        if (signInResult.IsLockedOut)
        {
            // The provider's assertion is the proof here, so an operator's lock may be worded (#5976).
            var lockedUser = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (lockedUser is { IsOperatorLocked: true })
                throw new OperatorLockedSignInException(lockedUser.OperatorLockKind!.Value, lockedUser.OperatorLockReason ?? string.Empty);

            return Results.Redirect(BuildSignInUrl(returnUrl, "locked"));
        }

        // No linked account — look up by email or create new. A malformed claim (whitespace, a typo'd
        // shape the provider itself normally wouldn't send) is treated the same as no email at all: never
        // create an account nobody can be reached at (#4761).
        if (!Email.TryCreate(ExternalLoginEmail.Trusted(info), out var googleEmail))
            return Results.Redirect(BuildSignInUrl(returnUrl, "google_no_email"));

        var email = googleEmail.Value;
        var userByEmail = await userManager.FindByEmailAsync(email);
        if (userByEmail is not null)
        {
            // #5191 — an unconfirmed address does not open this account. Refuses BEFORE AddLoginAsync,
            // so a refused attempt leaves no provider identity attached.
            if (RefuseSignInToAnUnprovenAddress(
                    userByEmail, deferredWork, ctx.Request, configuration, returnUrl) is { } unproven)
                return unproven;

            // Link Google identity to existing account.
            var addLoginResult = await userManager.AddLoginAsync(userByEmail, info);
            if (!addLoginResult.Succeeded)
                return Results.Redirect(BuildSignInUrl(returnUrl, "google_link_failed"));

            await signInManager.SignInAsync(userByEmail, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(returnUrl));
        }

        // DEC-432 — with Release.Account.KeyWithoutPhone on, the confirmed address is the new account's key and
        // no phone is asked.
        if (KeyWithoutPhone(ctx))
            return await BirthEmailKeyedAccountAsync(ctx, info, email, returnUrl, "google_create_failed", userManager, signInManager, cancellationToken);

        // New account via Google — an OAuth callback has no form to ask the phone number on, so #4821
        // routes here to the same post-OAuth interstitial HandleCompleteFacebookSignup already uses for
        // a missing email. The email is already known (the claim above); account creation itself moves
        // to HandleCompletePhoneSignup, once the phone is collected.
        var encodedReturn = Uri.EscapeDataString(SanitizeReturnUrl(returnUrl));
        return Results.Redirect($"/account/complete-phone-signup?returnUrl={encodedReturn}");
    }

    private static async Task<IResult> HandleLinkGoogle(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IAuthenticationSchemeProvider schemes)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var logins = await userManager.GetLoginsAsync(user);
        if (logins.Any(l => l.LoginProvider == SocialAuthSchemes.Google))
            return Results.Redirect("/account/settings/security?info=already_linked");

        if (!await IsProviderRegisteredAsync(schemes, SocialAuthSchemes.Google))
            return Results.Redirect("/account/settings/security?error=link_unavailable");

        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            SocialAuthSchemes.Google, "/account/link-google-callback", await userManager.GetUserIdAsync(user));
        return Results.Challenge(properties, [SocialAuthSchemes.Google]);
    }

    private static Task<IResult> HandleLinkGoogleCallback(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager)
        => CompleteExternalLinkAsync(
            ctx, userManager, signInManager, SocialAuthSchemes.Google, "linked", "link_failed");

    private static async Task<IResult> HandleUnlinkGoogle(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var logins = await userManager.GetLoginsAsync(user);
        var googleLogin = logins.FirstOrDefault(l => l.LoginProvider == SocialAuthSchemes.Google);
        if (googleLogin is null)
            return Results.Redirect("/account/settings/security?info=not_linked");

        // DEC-295 item 1 — any way but the last can go; the count is every way, not the external logins alone.
        var ways = await SignInWaysReader.ReadAsync(userManager, user, telegramBindings, ctx.RequestAborted);
        if (ways.Primary == SignInWay.Google)
            return Results.Redirect("/account/settings/security?error=primary_way");
        if (!ways.CanRemove(SignInWay.Google))
            return Results.Redirect("/account/settings/security?error=last_credential");

        await userManager.RemoveLoginAsync(user, googleLogin.LoginProvider, googleLogin.ProviderKey);
        return Results.Redirect("/account/settings/security?success=unlinked");
    }

    private static Task<IResult> HandleFacebookChallenge(
        SignInManager<FlowOSUser> signInManager,
        IAuthenticationSchemeProvider schemes,
        ISignInProviderAvailability availability,
        string? returnUrl,
        CancellationToken cancellationToken)
        => ChallengeExternalProviderAsync(
            signInManager, schemes, availability, SignInProviderKind.Facebook, SocialAuthSchemes.Facebook, "/account/facebook-callback", returnUrl, "facebook_unavailable", cancellationToken);

    /// <summary>
    /// #3349 — the properties MUST come from <see cref="SignInManager{TUser}.ConfigureExternalAuthenticationProperties"/>.
    /// It is what writes <c>Items["LoginProvider"]</c>, and <c>GetExternalLoginInfoAsync()</c> returns null
    /// without that key — so a hand-built <c>AuthenticationProperties</c> carrying only a RedirectUri sends the
    /// user through the whole provider dialog and then fails the callback every single time, for every provider
    /// and every user. That is what shipped: both sign-in doors were unreachable in production while the
    /// callback logic behind them was covered by tests that inject the login info directly.
    /// </summary>
    private static async Task<IResult> ChallengeExternalProviderAsync(
        SignInManager<FlowOSUser> signInManager,
        IAuthenticationSchemeProvider schemes,
        ISignInProviderAvailability availability,
        SignInProviderKind kind,
        string provider,
        string callbackPath,
        string? returnUrl,
        string unavailableError,
        CancellationToken cancellationToken)
    {
        // DEC-321: a provider the platform has not verified has no door, even by its plain URL.
        if (!await availability.IsVerifiedAsync(kind, cancellationToken) || !await IsProviderRegisteredAsync(schemes, provider))
            return Results.Redirect(BuildSignInUrl(returnUrl, unavailableError));

        var sanitized = SanitizeReturnUrl(returnUrl);
        var redirectUri = $"{callbackPath}?returnUrl={Uri.EscapeDataString(sanitized)}";
        var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUri);
        return Results.Challenge(properties, [provider]);
    }

    /// <summary>
    /// #3842 — <see cref="Results.Challenge(AuthenticationProperties, IList{string})"/> THROWS for a scheme
    /// nobody registered ("No authentication handler is registered for the scheme 'Google'"), and the
    /// resulting 500 carries an empty body, so the browser shows a blank page indistinguishable from a
    /// dropped connection. <c>AddSocialProviders</c> registers Google/Facebook only when
    /// <c>Auth:Social:*:ClientId</c>/<c>:AppId</c> is set, which on staging it was not.
    ///
    /// Hiding the buttons is not enough and never was: every door here is a plain URL. The sign-in page has
    /// hidden its provider buttons since #988 while <c>/account/google-challenge</c> stayed anonymous and
    /// live — a bookmark, a stale tab, or a crawler reached the same throw.
    ///
    /// Every <c>Results.Challenge</c> in this file is preceded by a call to this — the two sign-in doors
    /// via <see cref="ChallengeExternalProviderAsync"/>, the two link doors each in their own handler,
    /// because they redirect to the settings surface rather than to sign-in and so carry different codes.
    /// Adding a fourth provider door means adding the check with it; there is no single choke point that
    /// would do it for you.
    /// </summary>
    private static async Task<bool> IsProviderRegisteredAsync(
        IAuthenticationSchemeProvider schemes, string provider)
        => await schemes.GetSchemeAsync(provider) is not null;

    private static async Task<IResult> HandleFacebookCallback(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        ITenantRepository tenantRepository,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        string? returnUrl,
        CancellationToken cancellationToken)
    {
        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
            return Results.Redirect(BuildSignInUrl(returnUrl, "facebook_failed"));

        var signInResult = await signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

        if (signInResult.Succeeded)
        {
            var existingUser = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (existingUser?.TenantId is { } existingTenantId)
            {
                var tenant = await tenantRepository.FindAsync(existingTenantId, cancellationToken);
                if (tenant is not null && !tenant.IsFacebookSignInEnabled)
                {
                    await signInManager.SignOutAsync();
                    return Results.Redirect(BuildSignInUrl(returnUrl, "facebook_disabled"));
                }
            }
            return Results.Redirect(SanitizeReturnUrl(returnUrl));
        }

        if (signInResult.IsLockedOut)
        {
            // The provider's assertion is the proof here, so an operator's lock may be worded (#5976).
            var lockedUser = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
            if (lockedUser is { IsOperatorLocked: true })
                throw new OperatorLockedSignInException(lockedUser.OperatorLockKind!.Value, lockedUser.OperatorLockReason ?? string.Empty);

            return Results.Redirect(BuildSignInUrl(returnUrl, "locked"));
        }

        // Facebook may withhold the user's email — redirect to the completion page. A malformed claim
        // is routed the same way rather than trusted as-is: never create an account nobody can be
        // reached at (#4761).
        if (!Email.TryCreate(ExternalLoginEmail.Trusted(info), out var facebookEmail))
        {
            // DEC-432 item 9 — with the flag on there is no flow to ask for an address: the door says Facebook sent none and offers its other ways.
            if (KeyWithoutPhone(ctx))
                return Results.Redirect(BuildSignInUrl(returnUrl, "facebook_no_email"));

            var encodedReturn = Uri.EscapeDataString(SanitizeReturnUrl(returnUrl));
            return Results.Redirect($"/account/complete-facebook-signup?returnUrl={encodedReturn}");
        }

        var email = facebookEmail.Value;
        var userByEmail = await userManager.FindByEmailAsync(email);
        if (userByEmail is not null)
        {
            // #5191 — an unconfirmed address does not open this account. Refuses BEFORE AddLoginAsync,
            // so a refused attempt leaves no provider identity attached.
            if (RefuseSignInToAnUnprovenAddress(
                    userByEmail, deferredWork, ctx.Request, configuration, returnUrl) is { } unproven)
                return unproven;

            var addLoginResult = await userManager.AddLoginAsync(userByEmail, info);
            if (!addLoginResult.Succeeded)
                return Results.Redirect(BuildSignInUrl(returnUrl, "facebook_link_failed"));

            await signInManager.SignInAsync(userByEmail, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(returnUrl));
        }

        // DEC-432 — as for Google: the address Facebook vouches for is the key, and no phone is asked.
        if (KeyWithoutPhone(ctx))
            return await BirthEmailKeyedAccountAsync(ctx, info, email, returnUrl, "facebook_create_failed", userManager, signInManager, cancellationToken);

        // New account, email known from the claim — same #4821 interstitial as Google. Account creation
        // moves to HandleCompletePhoneSignup, once the phone is collected.
        var encodedPhoneReturn = Uri.EscapeDataString(SanitizeReturnUrl(returnUrl));
        return Results.Redirect($"/account/complete-phone-signup?returnUrl={encodedPhoneReturn}");
    }

    private static IResult HandleCompleteFacebookSignupPage(string? returnUrl)
    {
        // Render the Blazor page — the route is handled by the Blazor router.
        // This endpoint exists only to ensure the external auth cookie is validated server-side.
        return Results.Redirect($"/account/complete-facebook-signup-form?returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(returnUrl))}");
    }

    private static async Task<IResult> HandleCompleteFacebookSignup(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        [Microsoft.AspNetCore.Mvc.FromForm] CompleteFacebookSignupRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email))
            return Results.Redirect($"/account/complete-facebook-signup-form?returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(request.ReturnUrl))}&error=email_required");

        // #4761 — nothing else on this path ever checked the shape of what the person typed: any
        // non-blank string reached CreateAsync and was immediately marked EmailConfirmed, so a fat-fingered
        // domain (an extra/missing letter — the field is free text, not a picker) silently produced a new
        // account under an address nobody can be reached at, alongside whatever account the person actually
        // already had. Rejecting the malformed shape here doesn't recover a typo the system can't detect,
        // but it does close the one case it CAN catch before an unreachable account is created.
        if (!Email.TryCreate(request.Email, out var validatedEmail))
            return Results.Redirect($"/account/complete-facebook-signup-form?returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(request.ReturnUrl))}&error=invalid_email");

        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "facebook_session_expired"));

        var email = validatedEmail.Value;
        var userByEmail = await userManager.FindByEmailAsync(email);

        if (userByEmail is not null)
        {
            // #5191 — an unconfirmed address does not open this account. Refuses BEFORE AddLoginAsync,
            // so a refused attempt leaves no provider identity attached.
            if (RefuseSignInToAnUnprovenAddress(
                    userByEmail, deferredWork, ctx.Request, configuration, request.ReturnUrl) is { } unproven)
                return unproven;

            var addLoginResult = await userManager.AddLoginAsync(userByEmail, info);
            if (!addLoginResult.Succeeded)
                return Results.Redirect($"/account/complete-facebook-signup-form?returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(request.ReturnUrl))}&error=email_taken");

            await signInManager.SignInAsync(userByEmail, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(request.ReturnUrl));
        }

        // New account, email just typed here (Facebook withheld it) — chain into the #4821 phone
        // interstitial rather than creating the account yet. The typed email did not come through a
        // provider claim, so it has to be carried explicitly; HandleCompletePhoneSignup reads it back as
        // a hidden field instead of re-deriving it from GetExternalLoginInfoAsync's principal.
        var encodedReturn = Uri.EscapeDataString(SanitizeReturnUrl(request.ReturnUrl));
        var encodedEmail = Uri.EscapeDataString(email);
        return Results.Redirect($"/account/complete-phone-signup?returnUrl={encodedReturn}&email={encodedEmail}");
    }

    private static IResult HandleCompletePhoneSignupPage(string? returnUrl, string? email)
    {
        // Render the Blazor page — the route is handled by the Blazor router.
        // This endpoint exists only to ensure the external auth cookie is validated server-side.
        var url = $"/account/complete-phone-signup-form?returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(returnUrl))}";
        if (!string.IsNullOrWhiteSpace(email))
            url += $"&email={Uri.EscapeDataString(email)}";
        return Results.Redirect(url);
    }

    /// <summary>
    /// #4821 — closes the hole named in docs/ui/pages/account/sign-in/spec.md: «Continue with
    /// Google»/«Continue with Facebook» used to provision a full Student account with no phone at all,
    /// because an OAuth callback has no form to ask on. This is that form's FIRST phase, reached from
    /// the Google and Facebook new-account branches (email already known from the provider claim) and
    /// chained after HandleCompleteFacebookSignup when Facebook also withheld the email (carried
    /// through as a hidden field, since it never went through a provider claim this handler could
    /// re-read). #5143/DEC-117 — this phase only validates the number and sends an SMS code; account
    /// creation moves to <see cref="HandleCompletePhoneSignupConfirm"/>, once the code is in hand.
    /// </summary>
    private static async Task<IResult> HandleCompletePhoneSignup(
        HttpContext ctx,
        SignInManager<FlowOSUser> signInManager,
        UserManager<FlowOSUser> userManager,
        SendPhoneVerificationCodeHandler sendHandler,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        IDataProtectionProvider dataProtection,
        [Microsoft.AspNetCore.Mvc.FromForm] CompletePhoneSignupRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return Results.Redirect(CompletePhoneSignupRedirect(request.Email, request.ReturnUrl, "phone_number_required"));

        // AccountPhoneKey, not the contact PhoneNumber — the value SendPhoneVerificationCodeCommand and
        // VerifyPhoneVerificationCodeCommand both canonicalize with, so the number this phase validates
        // is the SAME shape those two calls key their code lookup on (DEC-117).
        if (!AccountPhoneKey.TryCreate(request.PhoneNumber.Trim(), out var phoneKey))
            return Results.Redirect(CompletePhoneSignupRedirect(request.Email, request.ReturnUrl, "phone_number_invalid"));

        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_session_expired"));

        // The email came either from the provider's own claim (Google always, Facebook when shared) or,
        // when Facebook withheld it, from the value HandleCompleteFacebookSignup carried through as a
        // hidden field — never re-typed here, this page asks for exactly one thing.
        var emailClaim = !string.IsNullOrWhiteSpace(request.Email)
            ? request.Email
            : ExternalLoginEmail.Trusted(info);

        if (!Email.TryCreate(emailClaim, out var validatedEmail))
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_no_email"));

        var email = validatedEmail.Value;
        var userByEmail = await userManager.FindByEmailAsync(email);
        if (userByEmail is not null)
        {
            // #5191 — an unconfirmed address does not open this account. Refuses BEFORE AddLoginAsync,
            // so a refused attempt leaves no provider identity attached.
            if (RefuseSignInToAnUnprovenAddress(
                    userByEmail, deferredWork, ctx.Request, configuration, request.ReturnUrl) is { } unproven)
                return unproven;

            // Another request for the same person completed first (double submit, two tabs) — link
            // rather than fail, and skip the SMS entirely: there is no new account to verify a phone
            // for. Whatever phone that account already carries is untouched.
            var addLoginResult = await userManager.AddLoginAsync(userByEmail, info);
            if (!addLoginResult.Succeeded)
                return Results.Redirect(CompletePhoneSignupRedirect(request.Email, request.ReturnUrl, "create_failed"));

            await signInManager.SignInAsync(userByEmail, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(request.ReturnUrl));
        }

        // The typed number is a DIFFERENT account's key (UserName is the canonical phone, unique) — not
        // this signup's phone to claim. Refuse before sending anything: an SMS this account has no use
        // for costs money, and letting the flow continue only reaches a doomed CreateAsync once Confirm
        // hits the same UserName-uniqueness violation (caught in review, #5143).
        if (await userManager.FindByNameAsync(phoneKey.Value) is not null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_already_registered"));

        // #5552, found in review — same miss as the check above, one shape wider: an account holding the
        // number under an email-shaped UserName is invisible to FindByNameAsync. The authoritative
        // refusal is on the confirm door, which is what writes; this one exists for the reason the check
        // above does — not to spend an SMS on a number this signup will be refused anyway.
        if (await AccountPhoneConflictLookup.FindAsync(userManager, phoneKey, excluding: null, cancellationToken)
                .ConfigureAwait(false) is not null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_held_by_another_sign_in"));

        try
        {
            await sendHandler.HandleAsync(
                new SendPhoneVerificationCodeCommand(phoneKey.Value, PhoneOtpPurpose.PhoneOwnership), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(CompletePhoneSignupRedirect(request.Email, request.ReturnUrl, MapOtpErrorCode(ex.Message)));
        }

        // #5205 — the provider's name claim, if it sent one, prefills the code step's name field. Facebook
        // sends none today and Google's depends on scopes, so this is a prefill and never a guarantee;
        // the field is what makes the absence visible instead of fabricated.
        CodeStepPhoneCookie.Store(ctx, dataProtection, CodeStepPhoneCookie.PhoneSignup, phoneKey.Value);
        return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl,
            fullName: info.Principal.FindFirstValue(ClaimTypes.Name)));
    }

    /// <summary>
    /// #5143/DEC-117 — the form's SECOND phase: verifies the SMS code against the phone
    /// <see cref="HandleCompletePhoneSignup"/> sent it to, then creates the account only once that
    /// verification succeeds. An account created through this door is created with
    /// <c>PhoneNumberConfirmed = true</c> from the start — never from the typed value alone.
    /// </summary>
    private static async Task<IResult> HandleCompletePhoneSignupConfirm(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ActivateStudentFacetHandler activateStudent,
        VerifyPhoneVerificationCodeHandler verifyHandler,
        IDeferredWork deferredWork,
        IConfiguration configuration,
        [Microsoft.AspNetCore.Mvc.FromForm] CompletePhoneSignupConfirmRequest request,
        CancellationToken cancellationToken)
    {
        // Phone shape validated FIRST (#5143, caught in review): the hidden phone field is
        // server-generated (phase 1's own canonical value), so an invalid shape here means tampering,
        // not a typo — nothing to preserve, start the door over. Checking this before the blank-Code
        // guard below matters: a blank Code with a tampered phone must not carry that raw, unvalidated
        // string into the code-step redirect, where the page would render it as "the number the code
        // was sent to" even though nothing was ever sent to it.
        if (!AccountPhoneKey.TryCreate(request.PhoneNumber, out var phoneKey))
            return Results.Redirect(CompletePhoneSignupRedirect(request.Email, request.ReturnUrl, "phone_number_invalid"));

        if (string.IsNullOrWhiteSpace(request.Code))
            return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, "otp_code_required"));

        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info is null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_session_expired"));

        // Email resolved and the double-submit race checked BEFORE the code is verified (#5143, caught
        // in review): VerifyPhoneVerificationCodeCommand consumes the one-time code as a side effect of
        // succeeding, so failing this door on a missing/invalid email AFTER that call would discard a
        // correctly-entered code for a reason that had nothing to do with it, forcing a restart from
        // phase 1 for an entirely new SMS.
        var emailClaim = !string.IsNullOrWhiteSpace(request.Email)
            ? request.Email
            : ExternalLoginEmail.Trusted(info);

        if (!Email.TryCreate(emailClaim, out var validatedEmail))
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_no_email"));

        var email = validatedEmail.Value;
        var userByEmail = await userManager.FindByEmailAsync(email);
        if (userByEmail is not null)
        {
            // #5191 — an unconfirmed address does not open this account. Refuses BEFORE AddLoginAsync,
            // so a refused attempt leaves no provider identity attached.
            if (RefuseSignInToAnUnprovenAddress(
                    userByEmail, deferredWork, ctx.Request, configuration, request.ReturnUrl) is { } unproven)
                return unproven;

            // Same double-submit race HandleCompletePhoneSignup already guards — nothing new to verify
            // a phone FOR, so this branch never touches the OTP at all: reserve login never changes an
            // EXISTING account's number (DEC-116/#5138), and this links + signs in without touching
            // whatever phone that account already carries.
            var addLoginResult = await userManager.AddLoginAsync(userByEmail, info);
            if (!addLoginResult.Succeeded)
                return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, "create_failed"));

            await signInManager.SignInAsync(userByEmail, isPersistent: false);
            return Results.Redirect(SanitizeReturnUrl(request.ReturnUrl));
        }

        // The typed number is a DIFFERENT account's key, not this signup's to claim (#5143, caught in
        // review). Refused BEFORE verifying: VerifyPhoneVerificationCodeCommand's own ConfirmAsync side
        // effect flips PhoneNumberConfirmed on WHATEVER account already carries this UserName — with no
        // relation to the email above — so verifying here would silently confirm a phone on an unrelated
        // account, and CreateAsync below would then fail on the same UserName-uniqueness violation
        // anyway, reporting a generic create_failed for what is really "not your number to claim".
        if (await userManager.FindByNameAsync(phoneKey.Value) is not null)
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_already_registered"));

        // #5552, found in review — the lookup above sees only accounts KEYED by the number, so an
        // account created before #5135 holds it in PhoneNumber under an email-shaped UserName and is
        // invisible there. Without this, THIS door creates a second account keyed by a number somebody
        // already holds and signs the person into the new, empty one — the same confirmed split
        // flowos-ops#1984 carried, manufactured from a create path rather than a write one. The sibling
        // create door (HandlePhoneDoorConfirm, #5403) has asked this since 2026-09-08; this one, reached
        // from Google's and Facebook's new-account branches, was never given it.
        //
        // NOT gated on Confirmed, unlike the sign-in branches: "create a second account answering to one
        // identifier" is wrong whether the other account PROVED the number or merely claimed it, which
        // is why the lookup deliberately reports both (see its own remarks). Refusing rather than
        // adopting, for the reason #5403 states: which of the two accounts is this person's is not a
        // question an OTP can answer, and adopting on that evidence hands over somebody's orders, CRM
        // row and personal data.
        //
        // Repeated here even though phase 1 already asked: this door is a separate POST and is reachable
        // without it, and it is the one that WRITES. A guard that only stands in the phase that spends
        // the SMS is a courtesy, not an invariant.
        var heldElsewhere = await AccountPhoneConflictLookup
            .FindAsync(userManager, phoneKey, excluding: null, cancellationToken)
            .ConfigureAwait(false);

        if (heldElsewhere is not null)
        {
            ctx.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("FlowOS.Web.Account.PhoneSignup")
                .LogWarning(
                    "The post-OAuth phone signup proved a number already held by account {AccountId}, "
                    + "whose key is not that number (confirmed: {Confirmed}); refusing rather than "
                    + "creating a second account. That account predates #5135 and needs its UserName "
                    + "migrated to the phone key (#5552)",
                    heldElsewhere.AccountId,
                    heldElsewhere.Confirmed);

            // The same code the sibling door uses for the identical situation, and the same remedy: a
            // UserName migration, not a merge.
            return Results.Redirect(BuildSignInUrl(request.ReturnUrl, "phone_held_by_another_sign_in"));
        }

        // #5205 — read straight from the form, NOT as a parameter of CompletePhoneSignupConfirmRequest.
        // The form mapper does not honour a C# optional-parameter default, so adding one there makes the
        // field MANDATORY for every post: a request without it is rejected as 400 before this handler
        // runs, and the person gets an error page instead of the banner below. Same trap and same
        // workaround as `Invite` in HandleRegister (#2168) — measured here too, the wrong-code test
        // started landing on /error/400.
        //
        // Checked BEFORE the OTP is consumed: VerifyPhoneVerificationCodeCommand spends the code, so
        // checking the name after it would cost the person a fresh SMS for a field they can see and fix.
        var displayName = (ctx.Request.HasFormContentType ? ctx.Request.Form["FullName"].ToString() : null)?.Trim();
        if (string.IsNullOrWhiteSpace(displayName))
            return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, "display_name_required"));
        // Server-side as well as the field's maxlength: an attribute is a courtesy to a browser, never a
        // constraint on a POST.
        if (displayName.Length > DisplayNameMaxLength)
            return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, "display_name_too_long", displayName));

        AccountPhoneKey confirmedPhone;
        try
        {
            confirmedPhone = await verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(phoneKey.Value, request.Code), cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, MapOtpErrorCode(ex.Message), displayName));
        }

        // #5205 — deliberately NOT `?? email`. StudentProfile.Provision refuses an empty display name, so
        // a fallback was the only way this flow could proceed, and the address is what it fell back to:
        // the account was then permanently named by its own email, which a studio roster and a public
        // profile both render. Same class as #4375 one path over, which fabricated from the local part.
        var newUser = FlowOSUser.CreatePlatformUser(confirmedPhone, email, AttributionCookie.Resolve(ctx));
        newUser.EmailConfirmed = true;
        // The code just verified above IS the evidence DEC-117 requires — set before CreateAsync, so an
        // account created through this door never exists without it (same rule as EmailConfirmed here
        // and PhoneNumberConfirmed on the Telegram-bound doors).
        newUser.PhoneNumberConfirmed = true;

        var createResult = await userManager.CreateAsync(newUser);
        if (!createResult.Succeeded)
            return Results.Redirect(CompletePhoneSignupCodeStepUrl(request.Email, request.ReturnUrl, "create_failed"));

        await userManager.AddLoginAsync(newUser, info);
        // Human-first Student, like every other sign-up door (#3225) — not a studio.
        await ProvisionStudentForNewUserAsync(
            newUser, displayName, userManager, roleManager, activateStudent, cancellationToken);
        ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueStudent(PlatformActorId.From(newUser.Id), personsOwnRequest: true);

        RegistrationIntentCookie.MarkNewAccount(ctx);
        CodeStepPhoneCookie.Clear(ctx, CodeStepPhoneCookie.PhoneSignup);
        await signInManager.SignInAsync(newUser, isPersistent: false);

        // #6673 — OAuth has no gate of its own, so the intent routes directly — unless the door carried a real
        // errand: a booking ReturnUrl (#5448) outranks a hint. The challenge already defaulted an absent
        // ReturnUrl to «Актуальне», so that default is what "no errand" looks like by now.
        //
        // #11954 — this account was created just above, so its first screen carries the signup_complete marker like the
        // phone door's does. A ReturnUrl under /s or /p loads no tag (DEC-331), so the helper leaves the marker off there.
        var returnUrl = SanitizeReturnUrl(request.ReturnUrl);
        var intent = RegistrationIntentCookie.Take(ctx);
        var intentScreen = intent is { } known ? RegistrationIntentCookie.FirstScreen(known) : null;
        var firstScreen = returnUrl == AuthenticatedHome && intentScreen is not null ? intentScreen : returnUrl;
        return Results.Redirect(SignupCompleteEvent.ForNewAccount(ctx, firstScreen, intent));
    }

    // Shared by both phone-signup redirect shapes below (caught in review, #5143 — was two independent
    // hand-rolled query builders that could drift on a future route/param rename). `phase`/`phone` are
    // the code-step's own params; the phone-1 redirect passes neither.
    private static string CompletePhoneSignupFormUrl(
        string? returnUrl, string? email, string? error, string? phase = null, string? fullName = null)
    {
        var url = "/account/complete-phone-signup-form?";
        // phase/phone lead when present — the code step's route is identified by `?phase=code` at the
        // front (tests and the razor page's phase switch both key off this), not by a param that could
        // sit anywhere in the string.
        if (!string.IsNullOrWhiteSpace(phase))
            url += $"phase={phase}&";
        url += $"returnUrl={Uri.EscapeDataString(SanitizeReturnUrl(returnUrl))}";
        if (!string.IsNullOrWhiteSpace(email))
            url += $"&email={Uri.EscapeDataString(email)}";
        if (!string.IsNullOrWhiteSpace(error))
            url += $"&error={error}";
        // #5205 — the name travels with the round-trip for the same reason email and phone do: a rejected
        // submit must not make the person retype what they already gave. It is also how the provider's
        // own name claim reaches the field as a prefill, so the common case is a confirmation, not typing.
        if (!string.IsNullOrWhiteSpace(fullName))
            url += $"&fullname={Uri.EscapeDataString(fullName)}";
        return url;
    }

    private static string CompletePhoneSignupRedirect(string? email, string? returnUrl, string error) =>
        CompletePhoneSignupFormUrl(returnUrl, email, error);

    // #5205 review (Tesseract) — `display_name` is `character varying(200) NOT NULL`
    // (20260616140142_InitRelationshipsSchema), and nothing between a public form and that column checked
    // it: a longer name passed every validation and died as a DbUpdateException, i.e. a 500 on an
    // unauthenticated door. The neighbouring Code field declares MaxLength="6", which is what made the
    // omission visible.
    //
    // #5221 — this is the ONE declaration, and it is shared by BOTH doors: the phone interstitial at
    // HandleCompletePhoneSignupConfirm and the register form at HandleRegister. #5205 and #5201 each
    // added their own, in different regions of this file, and #5206 said out loud that "whichever merges
    // second drops the duplicate line" — nobody did, and `main` stopped compiling in Release (CS0102).
    // Neither branch could see it *at the time it was built*: they built green separately and git found
    // no text conflict, because the two lines never touched. But the green on the second branch was
    // created 78 seconds BEFORE the first one merged and was still accepted 53 minutes AFTER — main is
    // `strict: false`, so GitHub never asks a stale branch to rebuild against the base it will land on.
    // The build that would have caught this is the one nobody requires (measured by Tesseract, #5221).
    // So if a third door needs this bound, it uses this constant; it does not declare a second.
    //
    // #5217 — and the NUMBER is not this file's to own either. The bound belongs to the column, the
    // column to the aggregate, and the aggregate now guards it (`ProfileDisplayName.MaxLength`, which
    // `StudentProfile`/`PractitionerProfile` enforce). This constant stays because a door that can say
    // «too long» before the round trip gives a better answer than an exception does — but it now
    // DERIVES the bound instead of restating it, so the two can no longer drift apart silently. A
    // literal here would be a second source of truth for a number that already has one.
    private const int DisplayNameMaxLength = ProfileDisplayName.MaxLength;

    // #5737 — a courtesy mirror of PractitionerProfile's own guard (same reasoning as the length bound
    // above: the aggregate is where this is ENFORCED, this is only what lets a door answer before the
    // round trip). Kept intentionally simple — "looks like an email" is a shape check, not RFC 5322
    // validation, and both callers only ever need to catch the case a person's own address ends up in a
    // PUBLIC display name field.
    private static readonly Regex DisplayNameLooksLikeEmailPattern =
        new(@"^\S+@\S+\.\S+$", RegexOptions.Compiled);

    /// <summary>The name a sign-in provider sent, when it can name a new account (DEC-432): not blank, within the column, not an address. Null means the account takes the
    /// placeholder and goes to the new-account name gate (DEC-121). One rule for Google, Facebook and Telegram (#12539).</summary>
    internal static string? UsableProviderName(string? providerName)
    {
        var name = providerName?.Trim();
        return !string.IsNullOrWhiteSpace(name) && name.Length <= DisplayNameMaxLength && !DisplayNameLooksLikeEmailPattern.IsMatch(name) ? name : null;
    }

    // #11917 — no number in the address: it rides the sealed cookie the send stored (CodeStepPhoneCookie).
    private static string CompletePhoneSignupCodeStepUrl(
        string? email, string? returnUrl, string? error = null, string? fullName = null) =>
        CompletePhoneSignupFormUrl(returnUrl, email, error, phase: "code", fullName: fullName);

    // Maps the dot-namespaced domain errors SendPhoneVerificationCodeCommand/VerifyPhoneVerificationCodeCommand
    // throw (FlowOS.Modules.Platform.Application.Identity) onto this door's own `?error=` copy keys —
    // same convention as every other typed domain error surfaced by this file.
    private static string MapOtpErrorCode(string domainError) => domainError switch
    {
        "account.phone_key_invalid" => "phone_number_invalid",
        // These two were ONE arm until #5278, and collapsing them turned a total outage of the only
        // sign-in door (DEC-121) into «try again» — a retry that can never succeed, offered to every
        // person on the stand, with nothing to distinguish it from a delivery blip. The handler
        // already refuses loudly and separately; the loudness was thrown away here.
        "auth.sms_provider_not_configured" => "otp_unavailable",
        "auth.phone_otp_send_failed" => "otp_send_failed",
        "auth.phone_otp_not_found" => "otp_not_found",
        "auth.phone_otp_already_used" => "otp_already_used",
        "auth.phone_otp_expired" => "otp_expired",
        "auth.phone_otp_attempts_exceeded" => "otp_attempts_exceeded",
        "auth.phone_otp_incorrect" => "otp_incorrect",
        // #8829 — two requests raced for one code twice in a row; this one's guess was not counted and not accepted, so the person types it
        // again. Never «accepted», and never a fact about the code.
        "auth.phone_otp_conflict" => "otp_incorrect",
        _ => "otp_send_failed",
    };

    private static async Task<IResult> HandleLinkFacebook(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        IAuthenticationSchemeProvider schemes)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var logins = await userManager.GetLoginsAsync(user);
        if (logins.Any(l => l.LoginProvider == SocialAuthSchemes.Facebook))
            return Results.Redirect("/account/settings/security?info=facebook_already_linked");

        if (!await IsProviderRegisteredAsync(schemes, SocialAuthSchemes.Facebook))
            return Results.Redirect("/account/settings/security?error=facebook_link_unavailable");

        var properties = signInManager.ConfigureExternalAuthenticationProperties(
            SocialAuthSchemes.Facebook, "/account/link-facebook-callback", await userManager.GetUserIdAsync(user));
        return Results.Challenge(properties, [SocialAuthSchemes.Facebook]);
    }

    private static Task<IResult> HandleLinkFacebookCallback(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager)
        => CompleteExternalLinkAsync(
            ctx, userManager, signInManager, SocialAuthSchemes.Facebook, "facebook_linked", "facebook_link_failed");

    /// <summary>
    /// #3349 — the other half of the linking flow, which never existed: both link challenges pointed the
    /// provider at /account/link-{provider}-callback and no such route was mapped, so the round trip ended
    /// on a 404 and no account was ever linked from the security settings.
    /// </summary>
    private static async Task<IResult> CompleteExternalLinkAsync(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        string provider,
        string successCode,
        string errorCode)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // The user id is the xsrf token the challenge stamped into the properties: it ties this callback to
        // the account that started the link, so a returning external identity cannot be attached elsewhere.
        var info = await signInManager.GetExternalLoginInfoAsync(await userManager.GetUserIdAsync(user));
        if (info is null || info.LoginProvider != provider)
            return Results.Redirect($"/account/settings/security?error={errorCode}");

        var addLoginResult = await userManager.AddLoginAsync(user, info);
        if (!addLoginResult.Succeeded)
            return Results.Redirect($"/account/settings/security?error={errorCode}");

        // The external cookie is a one-shot handoff; left behind it would let a later link attempt
        // complete against this stale identity.
        await ctx.SignOutAsync(IdentityConstants.ExternalScheme);
        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect($"/account/settings/security?success={successCode}");
    }

    private static async Task<IResult> HandleUnlinkFacebook(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var logins = await userManager.GetLoginsAsync(user);
        var facebookLogin = logins.FirstOrDefault(l => l.LoginProvider == SocialAuthSchemes.Facebook);
        if (facebookLogin is null)
            return Results.Redirect("/account/settings/security?info=facebook_not_linked");

        var ways = await SignInWaysReader.ReadAsync(userManager, user, telegramBindings, ctx.RequestAborted);
        if (ways.Primary == SignInWay.Facebook)
            return Results.Redirect("/account/settings/security?error=primary_way");
        if (!ways.CanRemove(SignInWay.Facebook))
            return Results.Redirect("/account/settings/security?error=last_credential");

        await userManager.RemoveLoginAsync(user, facebookLogin.LoginProvider, facebookLogin.ProviderKey);
        return Results.Redirect("/account/settings/security?success=facebook_unlinked");
    }


    private static async Task<IResult> HandleActivateStudent(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        ActivateStudentFacetHandler activateStudent,
        IStringLocalizer<SharedResource> shared,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var actorId = PlatformActorId.From(user.Id);
        // #12190 — never the key; an account with no name and no confirmed address is «Без імені».
        var displayName = AccountIdentity.Of(user, displayName: null).DoorName ?? shared["Account.Unnamed"];

        await activateStudent.HandleAsync(new ActivateStudentFacetCommand(actorId, displayName), ct);

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));
        if (!await userManager.IsInRoleAsync(user, FlowOSRoles.Student))
            await userManager.AddToRoleAsync(user, FlowOSRoles.Student);

        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect("/me/settings/disciplines");
    }

    private static async Task<IResult> HandleActivateTeacher(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        SignInManager<FlowOSUser> signInManager,
        IStudentProfileRepository studentRepo,
        ActivateTeacherHandler activateTeacher,
        IStringLocalizer<SharedResource> shared,
        CancellationToken ct)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        var actorId = PlatformActorId.From(user.Id);

        // #4375 — the account's real name lives on its StudentProfile (every account is provisioned as a
        // Student at registration with the person's own Повне ім'я, HandleRegister above), not on
        // FlowOSUser, which holds no display name at all. Deriving one from the email local-part here was
        // a fabricated fallback that became the practitioner's PERMANENT name (PractitionerProfile.Create
        // sets it once) — and the same fabricated value then read back as the account's own name on
        // /practitioner/settings → Безпека → Ім'я, since that field reads the practitioner facet, not the
        // student one. A missing StudentProfile should not happen (every account has one), but this is not
        // the place to assume it — fall back to the email local-part only if it is genuinely absent.
        //
        // #5737 — "absent" now also covers a StudentProfile whose own DisplayName is itself email-shaped
        // (a pre-existing row from before that field was guarded, or any other door that still lets one
        // through): PractitionerProfile.Create refuses it outright, and this handler has nothing to
        // recover with once that throws. Treated the same as a missing profile, not a special case.
        var student = await studentRepo.FindByActorAsync(actorId, ct);
        // #12190 — the fallback is a confirmed address's local part, never the key; with neither, «Без імені».
        var displayName = student?.DisplayName is { } studentName && !DisplayNameLooksLikeEmailPattern.IsMatch(studentName)
            ? studentName
            : AccountIdentity.Of(user, displayName: null).DoorName ?? shared["Account.Unnamed"];

        // #8497 — the BecomeTeacher sheet posts what the person chose; the command validates it again inside the write.
        var form = await ctx.Request.ReadFormAsync(ct);
        var slug = form["slug"].ToString();
        var city = form["city"].ToString().Trim();
        if (ctx.RequestServices.GetRequiredService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>().TryResolveLocality(city, out var catalogueCity))
            city = catalogueCity.NameUk;
        var disciplines = form["discipline"].Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).Distinct().ToList();
        var taxonomy = ctx.RequestServices.GetRequiredService<FlowOS.BuildingBlocks.Domain.Taxonomy.IDisciplineTaxonomyReader>();

        string Back(string outcome) =>
            QueryHelpers.AddQueryString("/activate", new Dictionary<string, string?> { ["teacher"] = outcome, ["slug"] = slug, ["city"] = city })
            + string.Concat(disciplines.Select(d => "&discipline=" + Uri.EscapeDataString(d)));

        var picked = new List<(string Name, string Category)>();
        foreach (var name in disciplines)
        {
            if (!taxonomy.TryGetElement(name, out var element))
                return Results.Redirect(Back("failed"));
            picked.Add((name, element));
        }

        try
        {
            await activateTeacher.HandleAsync(new ActivateTeacherCommand(actorId, displayName, picked, slug, city), ct);
        }
        catch (InvalidOperationException ex) when (ex.Message == "practitioner.slug_already_taken")
        {
            return Results.Redirect(Back("slug_taken"));
        }
        catch (InvalidOperationException)
        {
            return Results.Redirect(Back("failed"));
        }

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Teacher))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Teacher));
        if (!await userManager.IsInRoleAsync(user, FlowOSRoles.Teacher))
            await userManager.AddToRoleAsync(user, FlowOSRoles.Teacher);

        // D52-X60a — the teacher's role just appeared: the founder's second welcome (once per account, a space later does not repeat it).
        ctx.RequestServices.GetRequiredService<FlowOS.Web.Conversations.FounderWelcome>().QueueTeaching(actorId);

        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect(QueryHelpers.AddQueryString(AuthenticatedHome, "teacher_welcome", slug));
    }

    private static async Task<IResult> HandleActivateHost(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // Already provisioned — idempotent.
        if (user.TenantId is not null)
            return Results.Redirect(AuthenticatedHome);

        // No role precondition (#2562). The "role progression model" this used to enforce was asserted on
        // two doors and on none of the act — complete-host-onboarding provisions a tenant with no role check
        // at all — and it sent a student back to /settings, a route that stopped existing long before this
        // line did.
        return Results.Redirect("/onboarding/host");
    }

    private static async Task<IResult> HandleCompleteHostOnboarding(
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        SignInManager<FlowOSUser> signInManager,
        HostProvisioning provisioning,
        IStringLocalizer<PublicResource> localizer,
        [Microsoft.AspNetCore.Mvc.FromForm] CompleteHostOnboardingRequest request,
        CancellationToken cancellationToken)
    {
        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect("/account/sign-in");

        // Idempotent: already provisioned.
        if (user.TenantId is not null)
            return Results.Redirect(AuthenticatedHome);

        // #12190 — an untyped name falls back to the person's name or a confirmed address, never the key (then BuildStudioName's own fallback).
        var identity = AccountIdentity.Of(user, displayName: null);
        var email = identity.ConfirmedEmail ?? string.Empty;
        var placeName = request.PlaceName?.Trim();
        var displayName = string.IsNullOrWhiteSpace(placeName)
            ? identity.DoorName ?? string.Empty
            : placeName;
        // #4734 — a typed "Studio name" (page-canon: step 1, required non-empty to advance) IS the
        // studio's name, used verbatim; BuildStudioName's synthesized default is a fallback for the
        // untyped case only, matching HandleCreateStudio's own no-input path.
        var studioName = string.IsNullOrWhiteSpace(placeName)
            ? BuildStudioName(displayName, localizer)
            : placeName;

        // #2564 — the wizard's own first-space step; falls back to the same anonymous default every
        // other provisioning door uses when the host leaves it blank or types an invalid capacity.
        int? spaceCapacity = int.TryParse(request.SpaceCapacity, out var parsedCapacity) && parsedCapacity > 0
            ? parsedCapacity
            : null;

        await provisioning.ProvisionAsync(
            user,
            new HostProvisioningRequest(
                studioName,
                displayName,
                email,
                StreetAddress: request.StreetAddress,
                City: request.AddressLocality,
                Disciplines: request.Disciplines,
                SpaceName: request.SpaceName,
                SpaceCapacity: spaceCapacity),
            cancellationToken);

        // Reissue the auth cookie so the new tenant and role claims take effect immediately.
        await signInManager.RefreshSignInAsync(user);
        return Results.Redirect(AuthenticatedHome);
    }

    private static async Task<IResult> HandleLogout(
        SignInManager<FlowOSUser> signInManager)
    {
        await signInManager.SignOutAsync();
        // signedOut=1 — sw-register.js (#3839) reads it once to purge the app-shell service worker's
        // caches (defense-in-depth; the worker never caches tenant data — see service-worker.js).
        return Results.Redirect("/account/sign-in?signedOut=1");
    }

    // Identity's own failures carry a stable `Code` (its Description is localized prose we would then be
    // echoing again). Collapsed to the small set the banner can name: a duplicate UserName is a duplicate
    // PHONE since #5135 made the phone the key, and everything unrecognised gets one honest generic
    // sentence rather than nothing at all.
    private static string ClassifyRegistrationFailure(IdentityResult result)
    {
        var codes = result.Errors.Select(e => e.Code).ToArray();

        if (codes.Any(c => c == "DuplicateUserName")) return "phone_already_registered";
        if (codes.Any(c => c is "DuplicateEmail")) return "email_taken";
        if (codes.Any(c => c == "InvalidEmail")) return "email_invalid";
        if (codes.Any(c => c.StartsWith("Password", StringComparison.Ordinal))) return "password_too_weak";

        return "register_failed";
    }

    internal static string BuildSignInUrl(string? returnUrl, string error)
    {
        var url = $"/account/sign-in?error={error}";
        if (!string.IsNullOrWhiteSpace(returnUrl))
            url += $"&returnUrl={Uri.EscapeDataString(returnUrl)}";
        return url;
    }

    internal static string SanitizeReturnUrl(string? returnUrl)
    {
        if (string.IsNullOrWhiteSpace(returnUrl)) return AuthenticatedHome;
        if (!returnUrl.StartsWith('/')) return AuthenticatedHome;

        // Reject protocol-relative ("//host") and backslash ("/\host") forms: both
        // start with '/' but browsers resolve them off-site, which would be an open redirect.
        if (returnUrl.StartsWith("//", StringComparison.Ordinal) ||
            returnUrl.StartsWith("/\\", StringComparison.Ordinal))
            return AuthenticatedHome;

        // #11153: .NET 11 refuses a percent-encoded non-ASCII character here (/s/x/%D1%88…), which .NET 10 accepts, so every address
        // with a Ukrainian segment was lost after sign-in. The shape is checked with each encoded byte stood in by a letter that is not a
        // hex digit, so a broken escape stays broken.
        if (!Uri.IsWellFormedUriString(Regex.Replace(returnUrl, "%[0-9A-Fa-f]{2}", "z"), UriKind.Relative)) return AuthenticatedHome;
        return returnUrl;
    }
}

internal sealed record LoginRequest(string? Email, string? Password, string? ReturnUrl);
// Properties, not constructor parameters: the form binder refuses a positional record when a parameter's field is not posted, even with a default (#10594).
// DEC-158 (#6913): the confirmation field is optional — the forms no longer post it.
internal sealed record ChangePasswordRequest
{
    public string? CurrentPassword { get; init; }
    public string? NewPassword { get; init; }
    public string? ConfirmPassword { get; init; }
}

internal sealed record ChangeEmailRequest(string? Email);
internal sealed record ChangePhoneNumberRequest(string? NewPhoneNumber);
internal sealed record ChangePhoneNumberConfirmRequest(string? Code);

// Properties, NOT a positional record: the minimal-API form mapper treats every CONSTRUCTOR parameter
// as required and answers a missing one with a 400 (`Missing required value for constructor parameter`)
// — nullability does not exempt it. The door's own form always posts all three, so this only shows up
// where a caller legitimately omits one, which is every caller that has no invite.
internal sealed class PhoneDoorRequest
{
    public string? PhoneNumber { get; set; }
    public string? Invite { get; set; }
    public string? ReturnUrl { get; set; }

    // D52-X95 (#12891) — the name a «Шукаю» form's sheet asks for beside the number; read only when the return address is such a form.
    public string? DisplayName { get; set; }
}
internal sealed record ForgotPasswordRequest(string? Email);
internal sealed record PhoneClaimResolveRequest(string? Token, string? Answer);

internal sealed class PhoneDoorConfirmRequest
{
    public string? Code { get; set; }

    // #13407: read only when the sealed attempt is gone — with it, the attempt's own return address is the one followed.
    public string? ReturnUrl { get; set; }
}
internal sealed class CompleteProfileRequest
{
    public string? DisplayName { get; set; }
    public string? Email { get; set; }
}
internal sealed record ForgotPasswordPhoneRequest(string? PhoneNumber);
internal sealed record ForgotPasswordPhoneConfirmRequest(string? PhoneNumber, string? Code);
internal sealed record ResetPasswordRequest
{
    public string? Email { get; init; }
    public string? Token { get; init; }
    public string? Password { get; init; }
    public string? ConfirmPassword { get; init; }
}
internal sealed record CompleteFacebookSignupRequest(string? Email, string? ReturnUrl);
internal sealed record CompletePhoneSignupRequest(string? PhoneNumber, string? Email, string? ReturnUrl);
internal sealed record CompletePhoneSignupConfirmRequest(string? PhoneNumber, string? Code, string? Email, string? ReturnUrl);
internal sealed record CompleteHostOnboardingRequest(
    string? PlaceName,
    string? StreetAddress,
    string? AddressLocality,
    IReadOnlyList<string>? Disciplines,
    string? SpaceName,
    string? SpaceCapacity);
