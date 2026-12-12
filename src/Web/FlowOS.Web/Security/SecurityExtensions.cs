// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Text;

namespace FlowOS.Web.Security;

internal static class SecurityExtensions
{
    internal static IServiceCollection AddFlowOsSecurity(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddFlowOsAuthentication(configuration);
        services.AddFlowOsRateLimiting(configuration);
        services.AddFlowOsCors(configuration);
        return services;
    }

    private static IServiceCollection AddFlowOsAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var jwtSection = configuration.GetSection("Auth:Jwt");
        var issuer = jwtSection["Issuer"];
        var audience = jwtSection["Audience"];
        var signingKey = jwtSection["SigningKey"];

        if (string.IsNullOrWhiteSpace(signingKey))
            return services;

        // #3021 — a token used to be accepted on SIGNATURE AND LIFETIME ALONE whenever these two were
        // blank, which is exactly what shipped: ValidateIssuer/ValidateAudience were switched off by the
        // absence of a value. Nothing was exploitable, because only one component ever minted a token
        // under this key — but that is a property of there being ONE token type, not of the validation.
        // The day a second one exists under the same key, a token issued for another audience becomes
        // replayable here, and nothing would object.
        //
        // Blank now means "use the default" (FlowJwtDefaults), never "validate less". Validation below is
        // therefore unconditional. Demanding the settings instead was the first attempt and was wrong:
        // compose passes `${Auth__Jwt__Issuer:-}` — an explicit empty string — so it would have turned a
        // copied .env template into a refusal to start, and bought nothing a safe default doesn't give.
        // Safe is not the same as visible: a host that fell back looks identical to one configured on
        // purpose, so the resolution is carried forward and announced once at startup
        // (JwtConfigurationAnnouncer). Raised by Tesseract reviewing #3021 — the fix closed a hole in the
        // validation and opened a quiet one next to it.
        var resolution = FlowJwtDefaults.Resolve(issuer, audience);
        services.AddSingleton(resolution);
        services.AddHostedService<JwtConfigurationAnnouncer>();

        // JWT is added as an additional scheme for API endpoints only.
        // Identity cookie auth (registered by AddPlatformInfrastructure) remains the default
        // scheme so that unauthenticated Blazor page requests redirect to /account/sign-in
        // instead of receiving a 403 JWT challenge response.
        services
            .AddAuthentication()
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = resolution.Issuer,
                    ValidateAudience = true,
                    ValidAudience = resolution.Audience,
                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey))
                };
            });

        return services;
    }

    // #3347 — staging/prod publish web on 127.0.0.1:8080, reachable only through the cloudflared
    // tunnel container, so context.Connection.RemoteIpAddress is the tunnel's address for every
    // request and every visitor lands in one partition. The tunnel supplies the real client address
    // in CF-Connecting-IP, which is read explicitly here rather than via ForwardedHeaders/X-Forwarded-For
    // (#3345 leaves that header unprocessed on purpose: it is caller-supplied, and with KnownProxies
    // cleared, honouring it would let anyone mint their own partition and bypass the limiter). Falls
    // back to RemoteIpAddress when the header is absent, which is the case for local dev (no tunnel
    // in front) and for any deployment that isn't behind cloudflared.
    // Not private — #6246's PublicBookingPhoneStandingRateLimiter needs the same CF-Connecting-IP-first
    // resolution from the door endpoint (an HttpContext-bearing caller in this same assembly), so a second
    // copy of this logic doesn't drift from the one every RateLimitPartition above already keys on.
    internal static string ResolveClientIp(HttpContext context)
    {
        var forwarded = context.Request.Headers["CF-Connecting-IP"].ToString();
        if (!string.IsNullOrWhiteSpace(forwarded))
            return forwarded;

        return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    }

    private static IServiceCollection AddFlowOsRateLimiting(
        this IServiceCollection services, IConfiguration configuration)
    {
        // #2886 — the public conversion-lead form gets its OWN, much tighter per-IP cap than the general
        // "anonymous" browsing limit: a genuine practitioner submits ONE lead (a retry or two after a field
        // error at most), so a low ceiling is invisible to them but stops a bot flooding UNIQUE (email, city)
        // rows past the (email, lower(city)) dedupe index. Config-driven + toggleable (RateLimiting:Conversion:*).
        var conversionSection = configuration.GetSection("RateLimiting:Conversion");
        var conversionEnabled = conversionSection.GetValue("Enabled", true);
        var conversionPermitLimit = conversionSection.GetValue("PermitLimit", 5);
        var conversionWindowMinutes = conversionSection.GetValue("WindowMinutes", 10);

        // #4153 — the public /feedback form gets the same shape of tight per-IP cap as "conversion": a
        // genuine visitor sends one message (a retry or two after a field error), so a low ceiling stops a
        // flood without ever being visible to them. Config-driven + toggleable (RateLimiting:Feedback:*).
        var feedbackSection = configuration.GetSection("RateLimiting:Feedback");
        var feedbackEnabled = feedbackSection.GetValue("Enabled", true);
        var feedbackPermitLimit = feedbackSection.GetValue("PermitLimit", 5);
        var feedbackWindowMinutes = feedbackSection.GetValue("WindowMinutes", 10);

        // #5015 — same config-driven, toggleable shape as Conversion/Feedback above.
        var accountEmailSection = configuration.GetSection("RateLimiting:AccountEmail");
        var accountEmailEnabled = accountEmailSection.GetValue("Enabled", true);
        var accountEmailPermitLimit = accountEmailSection.GetValue("PermitLimit", 3);
        var accountEmailWindowMinutes = accountEmailSection.GetValue("WindowMinutes", 10);

        // #5063 — split off /account/change-email, which used to share "account-email" (below) with
        // /account/resend-confirmation. That counter had two jobs at once: capping outbound mail AND
        // being the only per-request brake on the CurrentPassword guess this door runs, because
        // UserManager.CheckPasswordAsync (unlike PasswordSignInAsync) never consults Identity lockout.
        // Sharing meant a few mistyped passwords here spent the SAME budget resend-confirmation needs —
        // exactly the person #5015 exists to help, mid-recovery on their own account, locked out of a
        // second try. HandleChangeEmail now also runs the guess through SignInManager.CheckPasswordSignInAsync
        // (Identity's own 5-attempts/15-minutes lockout, PlatformInfrastructureExtensions), so this
        // counter is free to be sized for its own combined job — its own mail send on success, plus the
        // per-request throttle around the guess before lockout ever engages — rather than inheriting the
        // mail-only number "account-email" was picked for.
        var accountEmailChangeSection = configuration.GetSection("RateLimiting:AccountEmailChange");
        var accountEmailChangeEnabled = accountEmailChangeSection.GetValue("Enabled", true);
        var accountEmailChangePermitLimit = accountEmailChangeSection.GetValue("PermitLimit", 5);
        var accountEmailChangeWindowMinutes = accountEmailChangeSection.GetValue("WindowMinutes", 15);

        // #5249 — the anonymous password-reset door. Its own section rather than AccountEmail's, which
        // is authenticated and partitioned per account: this door has no account to partition by, and
        // #5063's lesson is that one counter serving two jobs gets tuned for one of them.
        var passwordResetSection = configuration.GetSection("RateLimiting:AccountPasswordReset");
        var passwordResetEnabled = passwordResetSection.GetValue("Enabled", true);
        var passwordResetPermitLimit = passwordResetSection.GetValue("PermitLimit", 5);
        var passwordResetWindowMinutes = passwordResetSection.GetValue("WindowMinutes", 10);

        // #5139 — the two anonymous account doors. Same config-driven, toggleable shape as the
        // sections above, but SEPARATE sections on purpose: see the policies for why one counter must
        // not serve both.
        var loginSection = configuration.GetSection("RateLimiting:AccountLogin");
        var loginEnabled = loginSection.GetValue("Enabled", true);
        var loginPermitLimit = loginSection.GetValue("PermitLimit", 20);
        var loginWindowMinutes = loginSection.GetValue("WindowMinutes", 5);

        // #5325 — a passkey ASSERTION. Its own counter, following #5139's rule that one counter must not
        // serve two jobs: a passkey attempt costs an attacker a credential id they do not have, so it is
        // a far weaker enumeration lever than a password guess and wants a different ceiling — but it is
        // still a sign-in attempt and must not be unbounded.
        //
        // What is deliberately NOT here is the options half. `/account/passkey/request-options` is fired
        // by conditional mediation on EVERY paint of the sign-in door, before the person has done
        // anything at all, so metering it on any sign-in counter spends a person's budget merely for
        // opening the page — measured live: the door's own automatic request exhausted the login window
        // and the passkey path then 429'd for every visitor from that source. It reveals nothing (it
        // names no credential, by design) and so is left unmetered like the page it is part of.
        var passkeySection = configuration.GetSection("RateLimiting:PasskeyAssert");
        var passkeyEnabled = passkeySection.GetValue("Enabled", true);
        var passkeyPermitLimit = passkeySection.GetValue("PermitLimit", 30);
        var passkeyWindowMinutes = passkeySection.GetValue("WindowMinutes", 5);

        // #5136 — minting a Telegram sign-in nonce. Its OWN counter, and #5139 left this seam open on
        // purpose rather than inventing an endpoint to hang a policy on before the door existed.
        var tgSection = configuration.GetSection("RateLimiting:TelegramSignIn");
        var tgEnabled = tgSection.GetValue("Enabled", true);
        var tgPermitLimit = tgSection.GetValue("PermitLimit", 15);
        var tgWindowMinutes = tgSection.GetValue("WindowMinutes", 10);

        var registerSection = configuration.GetSection("RateLimiting:AccountRegister");
        var registerEnabled = registerSection.GetValue("Enabled", true);
        var registerPermitLimit = registerSection.GetValue("PermitLimit", 10);
        var registerWindowMinutes = registerSection.GetValue("WindowMinutes", 60);

        // #5147 — the phone-OTP send/verify doors, each its OWN counter for the same reason
        // account-register is not account-login's: send caps a real per-message COST (every permit is an
        // SMS FlowOS pays for), verify caps GUESSING — two different jobs, and coupling them would let a
        // guessing burst exhaust the budget that legitimate resends need.
        var phoneOtpSendSection = configuration.GetSection("RateLimiting:PhoneOtpSend");
        var phoneOtpSendEnabled = phoneOtpSendSection.GetValue("Enabled", true);
        var phoneOtpSendPermitLimit = phoneOtpSendSection.GetValue("PermitLimit", 5);
        var phoneOtpSendWindowMinutes = phoneOtpSendSection.GetValue("WindowMinutes", 15);

        var phoneOtpVerifySection = configuration.GetSection("RateLimiting:PhoneOtpVerify");
        var phoneOtpVerifyEnabled = phoneOtpVerifySection.GetValue("Enabled", true);
        var phoneOtpVerifyPermitLimit = phoneOtpVerifySection.GetValue("PermitLimit", 15);
        var phoneOtpVerifyWindowMinutes = phoneOtpVerifySection.GetValue("WindowMinutes", 15);

        // #6214 — the unauthenticated booking form's own OTP send/verify doors. Their OWN sections and
        // counters rather than sharing "phone-otp-send"/"-verify" above, for the #5063 reason every other
        // split in this file exists: a flood against ONE door must not spend the OTHER door's budget. A
        // visitor booking a class and a visitor registering an account are different populations hitting
        // different surfaces, and coupling their counters would let either exhaust the other's. Modeled
        // on ConversionForm's own per-IP shape (#2886) per this task's DoD — same 5/10-minute default.
        var bookingPhoneOtpSendSection = configuration.GetSection("RateLimiting:BookingPhoneOtpSend");
        var bookingPhoneOtpSendEnabled = bookingPhoneOtpSendSection.GetValue("Enabled", true);
        var bookingPhoneOtpSendPermitLimit = bookingPhoneOtpSendSection.GetValue("PermitLimit", 5);
        var bookingPhoneOtpSendWindowMinutes = bookingPhoneOtpSendSection.GetValue("WindowMinutes", 10);

        var bookingPhoneOtpVerifySection = configuration.GetSection("RateLimiting:BookingPhoneOtpVerify");
        var bookingPhoneOtpVerifyEnabled = bookingPhoneOtpVerifySection.GetValue("Enabled", true);
        var bookingPhoneOtpVerifyPermitLimit = bookingPhoneOtpVerifySection.GetValue("PermitLimit", 15);
        var bookingPhoneOtpVerifyWindowMinutes = bookingPhoneOtpVerifySection.GetValue("WindowMinutes", 15);

        // #6215 — /public/book/register, the checkbox-ON branch: each permit is an account-creation
        // attempt (UserManager.CreateAsync), not merely a code check, so this gets its own, tighter
        // counter rather than sharing "booking-phone-otp-verify" above — the #5063 reason every split in
        // this file exists: a flood against the cheaper OTP-check door must not spend the account-creation
        // door's budget, and vice versa.
        var bookingGuestRegisterSection = configuration.GetSection("RateLimiting:BookingGuestRegister");
        var bookingGuestRegisterEnabled = bookingGuestRegisterSection.GetValue("Enabled", true);
        var bookingGuestRegisterPermitLimit = bookingGuestRegisterSection.GetValue("PermitLimit", 10);
        var bookingGuestRegisterWindowMinutes = bookingGuestRegisterSection.GetValue("WindowMinutes", 15);

        // #5408/DEC-126 — the authenticated account-key phone change. Its OWN counters, partitioned per
        // ACCOUNT like "account-email" and for the same #5063 reason "phone-otp-send"/"-verify" are
        // split from each other: this is a different job (an authenticated identifier change) from the
        // anonymous sign-in/registration OTP doors, and each permit here is a real SMS spend once
        // TurboSMS is configured (flowos-ops#1866) — a low default on purpose. Send/confirm are their
        // own sections rather than one, matching phone-otp-send/-verify's own split (cost vs. guessing).
        var accountPhoneChangeSendSection = configuration.GetSection("RateLimiting:AccountPhoneChangeSend");
        var accountPhoneChangeSendEnabled = accountPhoneChangeSendSection.GetValue("Enabled", true);
        var accountPhoneChangeSendPermitLimit = accountPhoneChangeSendSection.GetValue("PermitLimit", 3);
        var accountPhoneChangeSendWindowMinutes = accountPhoneChangeSendSection.GetValue("WindowMinutes", 1440);

        var accountPhoneChangeConfirmSection = configuration.GetSection("RateLimiting:AccountPhoneChangeConfirm");
        var accountPhoneChangeConfirmEnabled = accountPhoneChangeConfirmSection.GetValue("Enabled", true);
        var accountPhoneChangeConfirmPermitLimit = accountPhoneChangeConfirmSection.GetValue("PermitLimit", 15);
        var accountPhoneChangeConfirmWindowMinutes = accountPhoneChangeConfirmSection.GetValue("WindowMinutes", 15);

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // Anonymous endpoints: 60 requests per minute per IP
            options.AddPolicy("anonymous", context =>
            {
                var ip = ResolveClientIp(context);
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // Authenticated endpoints: 300 requests per minute per tenant
            options.AddPolicy("authenticated", context =>
            {
                var tenantId = context.User.FindFirst("tenant_id")?.Value
                    ?? context.User.FindFirst("tenantId")?.Value
                    ?? ResolveClientIp(context);

                return RateLimitPartition.GetFixedWindowLimiter(tenantId, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 300,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #2886 — the conversion-lead endpoint: a tight per-IP cap (default 5 / 10 min), far below the
            // 60/min anonymous browsing limit. Toggle off with RateLimiting:Conversion:Enabled=false, which
            // makes the policy a pass-through (no limiter) so the endpoint stays reachable with the control
            // disabled. The 429 short-circuits BEFORE the handler, so a throttled burst persists no leads.
            options.AddPolicy("conversion", context =>
            {
                var ip = ResolveClientIp(context);
                if (!conversionEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = conversionPermitLimit,
                    Window = TimeSpan.FromMinutes(conversionWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #4153 — the feedback endpoint: a tight per-IP cap (default 5 / 10 min), same shape as
            // "conversion". Toggle off with RateLimiting:Feedback:Enabled=false, which makes the policy a
            // pass-through (no limiter) so the endpoint stays reachable with the control disabled. The 429
            // short-circuits BEFORE the handler, so a throttled burst persists no submissions.
            options.AddPolicy("feedback", context =>
            {
                var ip = ResolveClientIp(context);
                if (!feedbackEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);
                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = feedbackPermitLimit,
                    Window = TimeSpan.FromMinutes(feedbackWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5015 — /account/resend-confirmation's own allowance: one job only — capping outbound mail
            // to a person-supplied address, paid for in this domain's sending reputation. It used to also
            // guard /account/change-email's password check, sharing ONE counter across two jobs; #5063
            // split that door off onto "account-email-change" below, because three mistyped passwords
            // there spent this door's budget too, leaving the person #5015 exists to help — already
            // struggling with their address — unable to resend the letter for the rest of the window.
            // Partitioned per ACCOUNT rather than per IP: the endpoint is authenticated, so the account is
            // the thing worth capping, and an IP partition would let one person on a studio's wifi spend
            // everyone else's allowance. Keyed on the user id claim rather than on the name, because the
            // sibling change-email write moves UserName — a name partition would hand a person a fresh
            // allowance by changing their address.
            //
            // 3 per 10 minutes: a person who did not get the letter tries again, checks spam, tries once
            // more. Anything above that is a script or a mistake, and each permit spends real mail
            // reputation on a domain FlowOS shares with every other letter it sends.
            options.AddPolicy("account-email", context =>
            {
                var key = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.User.FindFirst("sub")?.Value
                    ?? ResolveClientIp(context);

                if (!accountEmailEnabled)
                    return RateLimitPartition.GetNoLimiter(key);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = accountEmailPermitLimit,
                    Window = TimeSpan.FromMinutes(accountEmailWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5063 — /account/change-email's own allowance, split off "account-email" above. Two jobs,
            // now stated rather than inherited silently: it caps this door's OWN outbound confirmation
            // mail on success, and it is the per-request throttle around the CurrentPassword guess
            // HandleChangeEmail runs on every call — including a failed one — before Identity's own
            // lockout (5 attempts / 15 minutes, PlatformInfrastructureExtensions) engages via
            // SignInManager.CheckPasswordSignInAsync. 5 per 15 minutes, matching Identity's own lockout
            // window rather than the mail-only number this inherited before the split: a genuine person
            // fixing a typo'd password gets the same headroom Identity already grants them account-wide,
            // and nothing here reaches back into resend-confirmation's separate mail budget.
            options.AddPolicy("account-email-change", context =>
            {
                var key = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.User.FindFirst("sub")?.Value
                    ?? ResolveClientIp(context);

                if (!accountEmailChangeEnabled)
                    return RateLimitPartition.GetNoLimiter(key);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = accountEmailChangePermitLimit,
                    Window = TimeSpan.FromMinutes(accountEmailChangeWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5249 — /account/forgot-password, which had no brake at all while its sibling
            // /account/forgot-password/phone had "phone-otp-send". That asymmetry was survivable while the
            // door paid for its own SMTP round-trip inline: the cost throttled the caller and fell on
            // nobody else. #5249 moved the send off the request thread precisely so the door answers in
            // constant time — which also made enqueuing cheap, and the queue it enqueues into is SHARED
            // with the recovery-code and confirmation-letter doors and bounded. Without a cap here, one
            // anonymous source posting one known address in a loop can fill that queue and have everyone
            // else's mail dropped. The brake belongs on the door that lost its natural one.
            //
            // Per SOURCE, since the door is anonymous by definition — an account partition is exactly what
            // this door refuses to admit it knows. 5 per 10 minutes: a person who did not get the letter
            // asks again and checks their spam folder; anything past that is a script.
            options.AddPolicy("account-password-reset", context =>
            {
                var ip = ResolveClientIp(context);
                if (!passwordResetEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = passwordResetPermitLimit,
                    Window = TimeSpan.FromMinutes(passwordResetWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5139 — /account/login. Until now the ONLY brake here was Identity lockout, which counts
            // 5 failures per ACCOUNT: it stops someone guessing one person's password and does nothing
            // at all about one source trying one guess against thousands of DIFFERENT accounts. Feature
            // #5132 turns that from a weakness into enumeration of a namespace — once the account key is
            // a phone number, "does this account exist" is asked by posting a number, and the answer is
            // worth having on its own even when the password is wrong.
            //
            // Partitioned per SOURCE, because the account partition is the one that already exists and
            // is precisely the one enumeration walks around. The cost is the known shared-IP tradeoff
            // (a studio's wifi is one partition), which is why the ceiling is set well above a human
            // and far below a script: 20 per 5 minutes lets a whole front desk mistype passwords, and
            // caps a source at ~5,760 guesses a day against a namespace of tens of millions.
            options.AddPolicy("account-login", context =>
            {
                var ip = ResolveClientIp(context);
                if (!loginEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = loginPermitLimit,
                    Window = TimeSpan.FromMinutes(loginWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5139 — /account/register, deliberately its OWN counter rather than sharing the login one.
            // #5063 is the lesson being applied: "account-email" ended up as one counter serving two
            // jobs, sized for the first, so the next person to tune it for either silently retunes the
            // other. These two doors are two jobs — login caps GUESSING an existing account, register
            // caps CREATING new ones — and they want different numbers and different windows for
            // unrelated reasons. Coupling them would also hand an attacker a way to lock legitimate
            // registration by exhausting the login budget, which is a second reason and not a
            // restatement of the first.
            //
            // 10 per hour: a person registers once, twice after a field error. A studio onboarding
            // several students from one wifi still fits; a script does not.
            // #5136 — three doors, three jobs, three counters. Login caps GUESSING an existing account,
            // register caps CREATING new ones, and this caps MINTING a nonce. Sharing any two would let a
            // flood of one lock out another, which is the #5063 lesson these policies exist to not repeat.
            //
            // Minting is cheap for us and useless to an attacker on its own — a nonce is worthless
            // without the session cookie that came with it — so the ceiling is set to stop a machine
            // filling the table, not to ration a person: 15 per 10 minutes covers someone retrying a
            // flaky Telegram hand-off several times over.
            // #11064 — opening a receipt costs one call to monobank with the payee's own token, so one person gets a small allowance of them.
            options.AddPolicy("payment-receipt", context => RateLimitPartition.GetFixedWindowLimiter(
                context.User.FindFirst(FlowOS.Web.Components.FlowClaimTypes.PlatformActorId)?.Value ?? ResolveClientIp(context),
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));

            options.AddPolicy("telegram-signin", context =>
            {
                var ip = ResolveClientIp(context);
                if (!tgEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = tgPermitLimit,
                    Window = TimeSpan.FromMinutes(tgWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            options.AddPolicy("passkey-assert", context =>
            {
                var ip = ResolveClientIp(context);
                if (!passkeyEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = passkeyPermitLimit,
                    Window = TimeSpan.FromMinutes(passkeyWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            options.AddPolicy("account-register", context =>
            {
                var ip = ResolveClientIp(context);
                if (!registerEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = registerPermitLimit,
                    Window = TimeSpan.FromMinutes(registerWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5147 — /account/phone-otp/send. IP-partitioned like account-register: this door is
            // anonymous (it exists precisely so an account can be created — there is no account to key
            // on yet). 5 per 15 minutes: a person requests a code, and resends once or twice after
            // "didn't arrive". Anything above that is a script and, unlike a login guess, each permit is
            // a real SMS FlowOS pays TurboSMS for.
            options.AddPolicy("phone-otp-send", context =>
            {
                var ip = ResolveClientIp(context);
                if (!phoneOtpSendEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = phoneOtpSendPermitLimit,
                    Window = TimeSpan.FromMinutes(phoneOtpSendWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5147 — /account/phone-otp/verify. The AGGREGATE already caps guesses against ONE code at
            // MaxAttempts (PhoneVerificationCode.Verify) — this is the second, independent brake: it caps
            // a single SOURCE trying many DIFFERENT phones/codes across many requests, which the
            // per-code ceiling cannot see at all.
            options.AddPolicy("phone-otp-verify", context =>
            {
                var ip = ResolveClientIp(context);
                if (!phoneOtpVerifyEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = phoneOtpVerifyPermitLimit,
                    Window = TimeSpan.FromMinutes(phoneOtpVerifyWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #6214 — /public/book/phone-otp/send. IP-partitioned, same shape as "phone-otp-send": this
            // door is anonymous by design (the whole point of #6211 is booking without an account), and
            // each permit is a real SMS spend once TurboSMS is configured.
            options.AddPolicy("booking-phone-otp-send", context =>
            {
                var ip = ResolveClientIp(context);
                if (!bookingPhoneOtpSendEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = bookingPhoneOtpSendPermitLimit,
                    Window = TimeSpan.FromMinutes(bookingPhoneOtpSendWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #6214 — /public/book/phone-otp/verify. The AGGREGATE already caps guesses against ONE code
            // at MaxAttempts (PhoneVerificationCode.Verify); this is the second, independent brake on one
            // SOURCE trying many different phones/codes, matching "phone-otp-verify"'s own reasoning.
            options.AddPolicy("booking-phone-otp-verify", context =>
            {
                var ip = ResolveClientIp(context);
                if (!bookingPhoneOtpVerifyEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = bookingPhoneOtpVerifyPermitLimit,
                    Window = TimeSpan.FromMinutes(bookingPhoneOtpVerifyWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #6215 — /public/book/register. IP-partitioned like its siblings above; anonymous by design
            // (the whole point of #6211), and each permit can mint a real account.
            options.AddPolicy("booking-guest-register", context =>
            {
                var ip = ResolveClientIp(context);
                if (!bookingGuestRegisterEnabled)
                    return RateLimitPartition.GetNoLimiter(ip);

                return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = bookingGuestRegisterPermitLimit,
                    Window = TimeSpan.FromMinutes(bookingGuestRegisterWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5408/DEC-126 — /account/change-phone-number. Partitioned per ACCOUNT (the endpoint is
            // authenticated, matching "account-email"'s reasoning exactly), not per IP: an IP partition
            // would let one person on a shared network spend everyone else's allowance. Low default (3
            // per day) because each permit is a real SMS spend once TurboSMS is configured.
            options.AddPolicy("account-phone-change", context =>
            {
                var key = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.User.FindFirst("sub")?.Value
                    ?? ResolveClientIp(context);

                if (!accountPhoneChangeSendEnabled)
                    return RateLimitPartition.GetNoLimiter(key);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = accountPhoneChangeSendPermitLimit,
                    Window = TimeSpan.FromMinutes(accountPhoneChangeSendWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #5408/DEC-126 — /account/change-phone-number/confirm. The AGGREGATE already caps guesses
            // against ONE code at MaxAttempts (PhoneVerificationCode.Verify) — this is the second,
            // independent brake, matching "phone-otp-verify"'s own reasoning: it caps one ACCOUNT
            // driving many confirm attempts across many requests, which the per-code ceiling alone
            // cannot see.
            options.AddPolicy("account-phone-change-confirm", context =>
            {
                var key = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? context.User.FindFirst("sub")?.Value
                    ?? ResolveClientIp(context);

                if (!accountPhoneChangeConfirmEnabled)
                    return RateLimitPartition.GetNoLimiter(key);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = accountPhoneChangeConfirmPermitLimit,
                    Window = TimeSpan.FromMinutes(accountPhoneChangeConfirmWindowMinutes),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // DEC-365 (#7378) — the answer to a phone-claim letter. The nonce is 256 bits and cannot be guessed, so this brake is not about guessing: it caps one
            // source driving the resolve door (a probe of the three failure screens is still a probe), well above a person who opens both links and presses a key.
            options.AddPolicy("account-phone-claim", context =>
                RateLimitPartition.GetFixedWindowLimiter(ResolveClientIp(context), _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(5),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                }));

            // #3537 — the address-suggestion proxy. Partitioned per USER, not per tenant: the quota being
            // protected is a third party's fair-use allowance that we now consume on everyone's behalf, and
            // a tenant partition would let one studio's staff exhaust it for the whole tenant. 120/min is
            // roughly four times what a human typing addresses can produce (300 ms debounce, 3-character
            // floor), so it constrains a script and not a person.
            options.AddPolicy("geo-suggest", context =>
            {
                var key = context.User.FindFirst("sub")?.Value
                    ?? context.User.Identity?.Name
                    ?? ResolveClientIp(context);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });

            // #6506 — the map-picker's tile fetch. Far above geo-suggest's 120/min: one map open fires a
            // burst of ~15-30 tiles at once (the visible grid plus its buffer), and every pan/zoom fires
            // another burst, so a per-keystroke-shaped budget would exhaust itself opening the map once.
            options.AddPolicy("geo-tile", context =>
            {
                var key = context.User.FindFirst("sub")?.Value
                    ?? context.User.Identity?.Name
                    ?? ResolveClientIp(context);

                return RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 600,
                    Window = TimeSpan.FromMinutes(1),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0
                });
            });
        });

        return services;
    }

    private static IServiceCollection AddFlowOsCors(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var allowedOrigins = configuration
            .GetSection("Security:AllowedOrigins")
            .Get<string[]>() ?? [];

        services.AddCors(options =>
        {
            options.AddDefaultPolicy(policy =>
            {
                if (allowedOrigins.Length > 0)
                    policy.WithOrigins(allowedOrigins);
                else
                    policy.WithOrigins("https://localhost");

                policy
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("X-Correlation-Id");
            });
        });

        return services;
    }
}
