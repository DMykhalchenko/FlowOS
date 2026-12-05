// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Relationships.Application.Commands;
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
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        ITeacherStudentInvitationClient teacherInvitations,
        IInstructorInvitationClient instructorInvitations,
        AcceptClientInvitationHandler accept,
        InvitationLandingResolver landings,
        TeacherInvitationRateLimiter rateLimiter,
        Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.SharedResource> shared,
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

        try
        {
            switch (landing.Kind)
            {
                case InvitationKind.Teacher:
                    // #6666 — the register path activates the Student facet before accepting (#6652); an account
                    // that reaches this line signed in may hold none (a teacher-only or legacy account), and the
                    // edge would otherwise open for a person with no StudentProfile. Idempotent.
                    // #12190 — the person's name or a confirmed address, never the key; with neither, «Без імені».
                    var displayName = AccountIdentity.Of(user, displayName: null).DoorName ?? shared["Account.Unnamed"];
                    await AccountEndpoints.ProvisionStudentForNewUserAsync(user, displayName, userManager, roleManager, activateStudent, ct);
                    await teacherInvitations.AcceptAsync(token, PlatformActorId.From(user.Id), ct);
                    break;
                case InvitationKind.Instructor:
                    await instructorInvitations.AcceptAsync(token, PlatformActorId.From(user.Id), ct);
                    // Boards InstructorInviteDone: the page tells the instructor where the classes went.
                    return Results.Redirect($"{Page(token)}?accepted=true");
                default:
                    var phone = user is { PhoneNumberConfirmed: true } ? user.PhoneNumber : null;
                    await accept.HandleAsync(new AcceptClientInvitationCommand(token, PlatformActorId.From(user.Id), phone), ct);
                    break;
            }
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(AuthScreen(error: ex.Message));
        }

        return Results.Redirect("/me/feed");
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
