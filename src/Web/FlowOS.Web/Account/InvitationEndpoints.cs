// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
namespace FlowOS.Web.Account;

// #2168 — /invite/{token}: the one door a person walks through to become a studio's student.
//
// It is a GET on a link that arrived through a channel nobody controls, opened by someone who may be signed
// in, signed in as someone else, or nobody at all. So it decides, and it never guesses:
//
//   · unknown / expired / spent token → say WHICH, on the auth screen. Silently landing a person on a
//     blank registration page is how an invitation becomes a shrug (an AC of this issue, deliberately).
//   · signed in                       → accept now. Someone who already uses FlowOS must not be made to
//     create a second account to become this studio's student.
//   · anonymous                       → carry the token into registration; HandleRegister spends it the
//     moment the account exists.
internal static class InvitationEndpoints
{
    public static WebApplication MapInvitationEndpoints(this WebApplication app)
    {
        app.MapGet("/invite/{token}", HandleInvite).AllowAnonymous();
        return app;
    }

    private static async Task<IResult> HandleInvite(
        string token,
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        GetInvitationByTokenQuery invitations,
        AcceptClientInvitationHandler accept,
        ITenantRepository tenants,
        CancellationToken ct)
    {
        var preview = await invitations.HandleAsync(token, ct);

        if (preview is null)
            return Results.Redirect(AuthScreen(error: "invite_unknown"));

        if (!preview.CanBeAccepted)
            return Results.Redirect(AuthScreen(error: preview.Reason));

        var studio = await tenants.FindAsync(preview.TenantId, ct);
        var studioName = studio?.Name ?? string.Empty;

        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
        {
            // Anonymous: register, carrying the token. The invitation is spent on the far side.
            var qs = $"mode=register&invite={Uri.EscapeDataString(token)}"
                   + $"&invited={Uri.EscapeDataString(preview.FirstName)}"
                   + $"&studio={Uri.EscapeDataString(studioName)}";
            return Results.Redirect($"/account/sign-in?{qs}");
        }

        // Signed in: the handshake is the whole of it — no new account, no second identity.
        try
        {
            var phone = user is { PhoneNumberConfirmed: true } ? user.PhoneNumber : null;
            await accept.HandleAsync(new AcceptClientInvitationCommand(token, PlatformActorId.From(user.Id), phone), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(AuthScreen(error: ex.Message));
        }

        return Results.Redirect("/me/feed");
    }

    private static string AuthScreen(string error)
        => $"/account/sign-in?error={Uri.EscapeDataString(error)}";
}
