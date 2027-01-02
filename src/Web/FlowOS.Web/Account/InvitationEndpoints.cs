// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Relationships;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Identity;
namespace FlowOS.Web.Account;

// #2168 — /invite/{token} is a page (InvitePage, #7528); this endpoint is what its key posts to.
//
// It is a POST on a link that arrived through a channel nobody controls, from someone who may be signed in,
// signed in as someone else, or nobody at all. So it decides, and it never guesses:
//
//   · signed in → accept now. Someone who already uses FlowOS must not be made to create a second account to
//     become this studio's student.
//   · anonymous → carry the token into registration; HandleRegister spends it the moment the account exists.
//   · a token that cannot be accepted goes back to the page, which names WHICH of the four reasons it is.
internal static class InvitationEndpoints
{
    public static WebApplication MapInvitationEndpoints(this WebApplication app)
    {
        app.MapPost("/invite/{token}/accept", HandleAccept).AllowAnonymous().DisableAntiforgery();
        return app;
    }

    private static string Page(string token) => $"/invite/{Uri.EscapeDataString(token)}";

    private static async Task<IResult> HandleAccept(
        string token,
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IInvitationClient invitations,
        InvitationLandingResolver landings,
        TeacherInvitationRateLimiter rateLimiter,
        CancellationToken ct)
    {
        // #6663 — before any token lookup: a refused source learns nothing about whether a token exists.
        if (!rateLimiter.TryAcquireLookup(SecurityExtensions.ResolveClientIp(ctx)))
            return Results.Redirect(Page(token));

        var landing = await landings.ResolveAsync(token, ct);
        if (landing.State != InvitationState.Pending)
            return Results.Redirect(Page(token));

        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
            return Results.Redirect(RegisterUrl(token, landing));

        InvitationLanding accepted;
        try
        {
            accepted = await invitations.AcceptAsync(token, PlatformActorId.From(user.Id), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(AuthScreen(error: ex.Message));
        }

        // Accepted or withdrawn between the two reads: the page names the reason.
        if (!accepted.ByThisPress)
            return Results.Redirect(Page(token));

        // Boards InstructorInviteDone: the page tells the instructor where the classes went.
        return Results.Redirect(accepted.Kind == InvitationKind.Instructor ? $"{Page(token)}?accepted=true" : "/me/feed");
    }

    // The banner on the registration screen reads «{studio} запрошує вас приєднатися як {name}» — a teacher's name
    // rides the same `studio` parameter.
    internal static string RegisterUrl(string token, InvitationLanding landing)
        => $"/account/sign-in?invite={Uri.EscapeDataString(token)}"
         + $"&invited={Uri.EscapeDataString(landing.InviteeName)}"
         + $"&studio={Uri.EscapeDataString(landing.InviterName)}";

    private static string AuthScreen(string error)
        => $"/account/sign-in?error={Uri.EscapeDataString(error)}";
}
