// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Account;

// #10061 — off unless VerificationStand:Enabled is set AND a secret of at least MinSecretLength characters
// is configured. Fail closed in both directions: Enabled in Production aborts the boot (the same answer the
// seed gives), and every refusal at the door is a bare 404, so the route does not announce itself.
internal sealed class VerificationStandOptions
{
    public const string SectionName = "VerificationStand";

    public bool Enabled { get; set; }

    public string Secret { get; set; } = string.Empty;
}

internal static class VerificationStandEndpoints
{
    public static WebApplication MapVerificationStandEndpoints(this WebApplication app)
    {
        var options = app.Services.GetRequiredService<IOptions<VerificationStandOptions>>().Value;
        if (!options.Enabled)
            return app;

        if (app.Environment.IsProduction())
            throw new InvalidOperationException(
                "verification_stand.forbidden_in_production (VerificationStand:Enabled must not be set in Production)");

        if (options.Secret.Length < VerificationStandSession.MinSecretLength)
            throw new InvalidOperationException(
                $"verification_stand.secret_too_short (VerificationStand:Secret needs at least {VerificationStandSession.MinSecretLength} characters)");

        app.MapPost("/account/stand-session", HandleStandSession)
           .AllowAnonymous()
           .RequireRateLimiting("account-login")
           .DisableAntiforgery();

        app.MapPost("/account/stand-session/phone-code", HandleStandPhoneCode)
           .AllowAnonymous()
           .RequireRateLimiting("account-login")
           .DisableAntiforgery();

        return app;
    }

    // The text the stand "sent" to a synthetic number, for a pass that drives a signed-out phone flow. Same
    // gate as the sign-in above: a signed, short-lived token, and only a synthetic number is ever answered.
    private static IResult HandleStandPhoneCode(
        IOptions<VerificationStandOptions> options,
        SyntheticSmsOutbox outbox,
        TimeProvider clock,
        [Microsoft.AspNetCore.Mvc.FromForm] StandPhoneCodeRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrWhiteSpace(request.Sig)
            || !VerificationStandSession.VerifyPhone(
                options.Value.Secret, request.Phone.Trim(), request.Exp, request.Sig, clock.GetUtcNow()))
            return Results.NotFound();

        return outbox.Latest(request.Phone.Trim()) is { } text ? Results.Text(text) : Results.NotFound();
    }

    private static async Task<IResult> HandleStandSession(
        SignInManager<FlowOSUser> signInManager,
        UserManager<FlowOSUser> userManager,
        IOptions<VerificationStandOptions> options,
        TimeProvider clock,
        [Microsoft.AspNetCore.Mvc.FromForm] StandSessionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Sig)
            || !VerificationStandSession.Verify(
                options.Value.Secret, request.Email.Trim(), request.Exp, request.Sig, clock.GetUtcNow()))
            return Results.NotFound();

        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null or { IsOperatorLocked: true })
            return Results.NotFound();

        await signInManager.SignInAsync(user, isPersistent: false);
        return Results.NoContent();
    }

    internal sealed record StandSessionRequest(string Email, long Exp, string Sig);

    internal sealed record StandPhoneCodeRequest(string Phone, long Exp, string Sig);
}
