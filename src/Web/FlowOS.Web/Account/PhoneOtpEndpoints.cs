// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #5147 — the SMS reserve channel's own send/verify surface (DEC-117). Deliberately a small JSON API,
// not a form+redirect page like the rest of this folder: these two calls are a STEP inside a door
// (CompletePhoneSignupPage, HandleRegister's own phone field), not a door of their own — the caller
// posts a phone, gets a code by SMS, then posts the code back before continuing its own flow. Wiring
// either existing door to call these is #5143's and a future HandleRegister task's job, not this one's
// — see the Feature's own scope note (#5147).
//
// Anonymous, deliberately: the whole point is confirming a phone number BEFORE any account exists.
public static class PhoneOtpEndpoints
{
    public static WebApplication MapPhoneOtpEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/account/phone-otp").AllowAnonymous();

        group.MapPost("/send", HandleSend)
             .RequireRateLimiting("phone-otp-send");

        group.MapPost("/verify", HandleVerify)
             .RequireRateLimiting("phone-otp-verify");

        return app;
    }

    private static async Task<IResult> HandleSend(
        SendPhoneVerificationCodeHandler handler,
        [Microsoft.AspNetCore.Mvc.FromBody] SendPhoneOtpRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await handler.HandleAsync(
                new SendPhoneVerificationCodeCommand(request.PhoneNumber ?? string.Empty, PhoneOtpPurpose.PhoneOwnership),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(PhoneOtpErrorResponse.From(ex));
        }

        return Results.Ok();
    }

    private static async Task<IResult> HandleVerify(
        VerifyPhoneVerificationCodeHandler handler,
        [Microsoft.AspNetCore.Mvc.FromBody] VerifyPhoneOtpRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            await handler.HandleAsync(
                new VerifyPhoneVerificationCodeCommand(request.PhoneNumber ?? string.Empty, request.Code ?? string.Empty),
                cancellationToken);
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(PhoneOtpErrorResponse.From(ex));
        }

        return Results.Ok();
    }
}

internal sealed record SendPhoneOtpRequest(string? PhoneNumber);
internal sealed record VerifyPhoneOtpRequest(string? PhoneNumber, string? Code);

/// <c>Error</c> is one of the dot-namespaced domain error keys thrown by the OTP handlers
/// (<c>account.phone_key_invalid</c>, <c>auth.phone_otp_incorrect</c>, etc.) — the caller maps it to
/// copy, same convention as every other typed domain error in this codebase. #7496 — <c>AttemptsLeft</c>
/// follows a wrong code (0 once the code is locked) and <c>RetryAfterSeconds</c> a resend that came too soon;
/// both are absent from every other refusal.
internal sealed record PhoneOtpErrorResponse(string Error, int? AttemptsLeft = null, int? RetryAfterSeconds = null)
{
    public static PhoneOtpErrorResponse From(InvalidOperationException ex) => ex is PhoneOtpRefusedException refused
        ? new PhoneOtpErrorResponse(refused.Message, refused.AttemptsLeft, refused.RetryAfterSeconds)
        : new PhoneOtpErrorResponse(ex.Message);
}
