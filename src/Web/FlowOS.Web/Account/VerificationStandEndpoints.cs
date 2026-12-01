// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Seeding;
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

    // FlowOS#11172 — an OPTIONAL LiqPay sandbox pair for the stand (never a live key, never in the repository: the stand's secret store carries it, `VerificationStand__LiqPaySandbox{Public,Private}Key`). When both are
    // set, the `student-payments` scenario connects them instead of the declared placeholder, so the stand's booking link can offer the card row and the help capture can walk the pay steps; when either is empty
    // the placeholder stays. The pair is read only by that scenario and is never logged or listed.
    public string LiqPaySandboxPublicKey { get; set; } = string.Empty;

    public string LiqPaySandboxPrivateKey { get; set; } = string.Empty;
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

        // FlowOS#11048 — the stand-state door: list the catalogue, reset one state to a new generation. Same switch, same secret, same bare 404 for every refusal as the two routes above, and
        // therefore absent where the switch is off and impossible to enable in Production (the check above runs first).
        app.MapGet("/stand/states", HandleStandStates)
           .AllowAnonymous()
           .RequireRateLimiting("account-login");

        app.MapPost("/stand/states/{name}/reset", HandleStandStateReset)
           .AllowAnonymous()
           .RequireRateLimiting("account-login")
           .DisableAntiforgery();

        // The end of a session state (D7): hides the current generation and seeds nothing; the weekly purge erases it.
        app.MapPost("/stand/states/{name}/archive", HandleStandStateArchive)
           .AllowAnonymous()
           .RequireRateLimiting("account-login")
           .DisableAntiforgery();

        return app;
    }

    internal const string ListAction = "states";
    internal const string ResetAction = "reset";
    internal const string ArchiveAction = "archive";

    private static IResult HandleStandStates(
        IOptions<VerificationStandOptions> options, TimeProvider clock, long? exp, string? sig)
    {
        if (!VerificationStandSession.VerifyAction(options.Value.Secret, ListAction, "-", exp ?? 0, sig ?? "", clock.GetUtcNow()))
            return Results.NotFound();

        return Results.Json(StandCatalog.All.Select(StandStateListing.Of));
    }

    private static Task<IResult> HandleStandStateReset(
        string name,
        IOptions<VerificationStandOptions> options,
        TimeProvider clock,
        [Microsoft.AspNetCore.Mvc.FromServices] StandStateReset reset,
        [Microsoft.AspNetCore.Mvc.FromForm] StandStateResetRequest request,
        CancellationToken cancellationToken) =>
        RunStateActionAsync(ResetAction, name, options, clock, request, () => reset.ResetAsync(name, cancellationToken));

    private static Task<IResult> HandleStandStateArchive(
        string name,
        IOptions<VerificationStandOptions> options,
        TimeProvider clock,
        [Microsoft.AspNetCore.Mvc.FromServices] StandStateReset reset,
        [Microsoft.AspNetCore.Mvc.FromForm] StandStateResetRequest request,
        CancellationToken cancellationToken) =>
        RunStateActionAsync(ArchiveAction, name, options, clock, request, () => reset.ArchiveStateAsync(name, cancellationToken));

    private static async Task<IResult> RunStateActionAsync(
        string action, string name, IOptions<VerificationStandOptions> options, TimeProvider clock, StandStateResetRequest request, Func<Task<StandResetResult>> run)
    {
        if (!VerificationStandSession.VerifyAction(options.Value.Secret, action, name, request.Exp ?? 0, request.Sig ?? "", clock.GetUtcNow()))
            return Results.NotFound();

        try
        {
            return Results.Json(await run().ConfigureAwait(false));
        }
        catch (InvalidOperationException ex) when (ex.Message == "stand.state_unknown")
        {
            return Results.NotFound();
        }
        catch (InvalidOperationException ex) when (ex.Message is "stand.state_has_no_data" or "stand.state_not_resettable")
        {
            return Results.Conflict(new { error = ex.Message });
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A scenario refused by the domain while it seeded: the reset did not finish, and the door says which rule refused instead of letting it escape as an unhandled exception.
            return Results.Json(new { error = ex.Message }, statusCode: StatusCodes.Status500InternalServerError);
        }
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

    internal sealed record StandStateResetRequest(long? Exp, string? Sig);
}
