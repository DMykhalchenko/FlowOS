// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Account;
using FlowOS.Web.Telegram;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Booking;

/// <summary>
/// #6214 — the phone-verification step for the unauthenticated booking form (#6211): proves the
/// visitor's TYPED phone before the booking that follows can pass <c>Booking.Create</c>'s
/// <c>bookerHasVerifiedPhone</c> escape (#5317, locked in for this caller shape by #6212). A small JSON
/// API, not a form+redirect page — the same shape <see cref="PhoneOtpEndpoints"/> already uses for a
/// step INSIDE a flow rather than a door of its own.
/// </summary>
/// <remarks>
/// Deliberately reuses <see cref="PhoneDoorChannel"/> rather than <see cref="PhoneOtpEndpoints"/>'s own
/// send/verify: that generic surface is SMS-only (<see cref="SendPhoneVerificationCodeHandler.HandleAsync"/>
/// never consults Telegram), while this task's own DoD requires the same Telegram-first/SMS-reserve
/// order DEC-116/DEC-117 already rule for every other OTP door — <see cref="PhoneDoorChannel"/> is the
/// one place that choice is made, shared rather than copied for the #5322 reason its own doc comment
/// states.
///
/// Under its own <see cref="PhoneOtpPurpose.UnauthenticatedBooking"/> — see that value's own comment for
/// why sharing <see cref="PhoneOtpPurpose.PhoneOwnership"/> would be a hazard, not a convenience.
/// </remarks>
public static class PublicBookingPhoneOtpEndpoints
{
    public static WebApplication MapPublicBookingPhoneOtpEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/public/book/phone-otp").AllowAnonymous();

        group.MapPost("/send", HandleSend)
             .RequireRateLimiting("booking-phone-otp-send");

        group.MapPost("/verify", HandleVerify)
             .RequireRateLimiting("booking-phone-otp-verify");

        return app;
    }

    private static async Task<IResult> HandleSend(
        SendPhoneVerificationCodeHandler sendHandler,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        IPlatformTelegramBotSender telegramSender,
        ILoggerFactory loggerFactory,
        [Microsoft.AspNetCore.Mvc.FromBody] BookingPhoneOtpSendRequest request,
        CancellationToken cancellationToken)
    {
        if (!AccountPhoneKey.TryCreate(request.PhoneNumber ?? string.Empty, out var phoneKey))
            return Results.BadRequest(new PhoneOtpErrorResponse("account.phone_key_invalid"));

        try
        {
            await PublicBookingPhoneOtpChannel.SendAsync(
                phoneKey, sendHandler, userManager, telegramBindings, telegramSender, cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            // No account-existence question to protect here (#5292's reticence is about whether a NUMBER
            // is already registered) — UnauthenticatedBooking never answers that, so a send failure is
            // reported rather than swallowed: the visitor is mid-booking and needs to know the code never
            // arrived, not left waiting on one that will never come.
            loggerFactory.CreateLogger(typeof(PublicBookingPhoneOtpEndpoints))
                .LogWarning(ex, "Booking phone OTP could not be sent");
            return Results.BadRequest(new PhoneOtpErrorResponse(ex.Message));
        }

        return Results.Ok();
    }

    private static async Task<IResult> HandleVerify(
        VerifyPhoneVerificationCodeHandler verifyHandler,
        [Microsoft.AspNetCore.Mvc.FromBody] BookingPhoneOtpVerifyRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await verifyHandler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(
                    request.PhoneNumber ?? string.Empty,
                    request.Code ?? string.Empty,
                    PhoneOtpPurpose.UnauthenticatedBooking),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new PhoneOtpErrorResponse(ex.Message));
        }

        return Results.Ok();
    }
}

internal sealed record BookingPhoneOtpSendRequest(string? PhoneNumber);
internal sealed record BookingPhoneOtpVerifyRequest(string? PhoneNumber, string? Code);

/// <summary>
/// #6215 — the Telegram-first/SMS-reserve send orchestration <see cref="PublicBookingPhoneOtpEndpoints"/>'s
/// own HTTP door used to own outright, extracted so <c>BookingPage.razor</c>'s interactive circuit can
/// issue the SAME code the same way without a same-process HTTP round trip through its own door. One
/// orchestration, two callers — not a JSON API the page calls itself, which would add a network hop for
/// no reason a Blazor Server circuit needs one.
/// </summary>
internal static class PublicBookingPhoneOtpChannel
{
    public static async Task SendAsync(
        AccountPhoneKey phoneKey,
        SendPhoneVerificationCodeHandler sendHandler,
        UserManager<FlowOSUser> userManager,
        IPlatformTelegramBindingRepository telegramBindings,
        IPlatformTelegramBotSender telegramSender,
        CancellationToken cancellationToken)
    {
        // #5292/DEC-122 (channel order reversed by DEC-152) ruling 5's channel choice: free where an active binding already proves Telegram
        // works for this number, SMS otherwise. Most visitors reaching this door have neither an account
        // nor a binding yet (the whole point of #6211 is booking without one) and fall straight to the SMS
        // branch below — but a RETURNING visitor who leaves the registration checkbox unticked may already
        // have both, and this reuses the same lookup every other door makes rather than re-deriving the
        // question for a fourth time.
        var botConfigured = telegramSender.IsConfigured;
        var telegramChatId = await PhoneDoorChannel.ResolveActiveTelegramChatIdAsync(
            phoneKey, userManager, telegramBindings, botConfigured, cancellationToken);

        if (telegramChatId is not null)
        {
            var (otp, delivered) = await PhoneDoorChannel.SendVerificationCodeViaTelegramAsync(
                telegramChatId.Value, phoneKey, PhoneOtpPurpose.UnauthenticatedBooking, sendHandler,
                telegramSender, PlatformTelegramReplies.VerificationCode, cancellationToken);

            // #5300/DEC-122 ruling 6's fallback: the binding already proves Telegram works for this
            // person, so a failed send here means the bot itself is unreachable, not that the person
            // lacks Telegram — recovery already falls back for exactly this reason. Texts the code
            // Telegram already minted (#5299) rather than issuing a second one.
            if (!delivered)
                await sendHandler.SendIssuedAsync(otp, cancellationToken);
        }
        else
        {
            await sendHandler.HandleAsync(
                new SendPhoneVerificationCodeCommand(phoneKey.Value, PhoneOtpPurpose.UnauthenticatedBooking),
                cancellationToken);
        }
    }
}
