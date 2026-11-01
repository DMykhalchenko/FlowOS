// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Relationships;
using FlowOS.Web.Security;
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
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        ITeacherStudentInvitationClient teacherInvitations,
        IInstructorInvitationClient instructorInvitations,
        GetInvitationByTokenQuery invitations,
        AcceptClientInvitationHandler accept,
        ITenantRepository tenants,
        TeacherInvitationRateLimiter rateLimiter,
        CancellationToken ct)
    {
        // #6663 — before any token lookup: a refused source learns nothing about whether a token exists.
        if (!rateLimiter.TryAcquireLookup(SecurityExtensions.ResolveClientIp(ctx)))
            return Results.Redirect(AuthScreen(error: DomainErrorCodes.Relationships.InvitationRateLimited));

        // #6652 — a teacher's personal invitation lives in its own token space; ask it first, and fall
        // through to the studio's client invitation when the token is not one of theirs.
        var landing = await teacherInvitations.PreviewAsync(token, ct);
        if (landing.State != TeacherInvitationPreviewState.NotFound)
            return await HandleTeacherInvite(token, landing, ctx, userManager, roleManager, activateStudent, teacherInvitations, ct);

        // #7437 — an instructor's invitation by phone: a third token space, disjoint from the other two.
        var instructor = await instructorInvitations.PreviewAsync(token, ct);
        if (instructor.State != InstructorInvitationPreviewState.NotFound)
            return await HandleInstructorInvite(token, instructor, ctx, userManager, instructorInvitations, tenants, ct);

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

    private static async Task<IResult> HandleInstructorInvite(
        string token,
        InstructorInvitationPreview preview,
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        IInstructorInvitationClient instructorInvitations,
        ITenantRepository tenants,
        CancellationToken ct)
    {
        switch (preview.State)
        {
            case InstructorInvitationPreviewState.Expired:
                return Results.Redirect(AuthScreen(error: "practitioner.instructor_invitation_expired"));
            case InstructorInvitationPreviewState.Revoked:
                return Results.Redirect(AuthScreen(error: "practitioner.instructor_invitation_revoked"));
        }

        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
        {
            if (preview.State == InstructorInvitationPreviewState.Accepted)
                return Results.Redirect(AuthScreen(error: "practitioner.instructor_invitation_already_accepted"));

            var studio = preview.TenantId is { } tenantId ? await tenants.FindAsync(tenantId, ct) : null;
            var qs = $"mode=register&invite={Uri.EscapeDataString(token)}"
                   + $"&invited={Uri.EscapeDataString(preview.InviteeName)}"
                   + $"&studio={Uri.EscapeDataString(studio?.Name ?? string.Empty)}";
            return Results.Redirect($"/account/sign-in?{qs}");
        }

        try
        {
            await instructorInvitations.AcceptAsync(token, PlatformActorId.From(user.Id), ct);
        }
        catch (InvalidOperationException ex)
        {
            return Results.Redirect(AuthScreen(error: ex.Message));
        }

        return Results.Redirect("/me/feed");
    }

    private static async Task<IResult> HandleTeacherInvite(
        string token,
        TeacherInvitationLanding landing,
        HttpContext ctx,
        UserManager<FlowOSUser> userManager,
        RoleManager<FlowOSRole> roleManager,
        ActivateStudentFacetHandler activateStudent,
        ITeacherStudentInvitationClient teacherInvitations,
        CancellationToken ct)
    {
        switch (landing.State)
        {
            case TeacherInvitationPreviewState.Expired:
                return Results.Redirect(AuthScreen(error: "relationships.invitation_expired"));
            case TeacherInvitationPreviewState.Revoked:
                return Results.Redirect(AuthScreen(error: "relationships.invitation_revoked"));
        }

        var user = await userManager.GetUserAsync(ctx.User);
        if (user is null)
        {
            if (landing.State == TeacherInvitationPreviewState.Accepted)
                return Results.Redirect(AuthScreen(error: "relationships.invitation_already_accepted"));

            // The banner reads «{teacher} запрошує вас приєднатися як {name}» — the teacher's name rides
            // the same `studio` parameter the studio invitation uses.
            var qs = $"mode=register&invite={Uri.EscapeDataString(token)}"
                   + $"&invited={Uri.EscapeDataString(landing.InviteeName)}"
                   + $"&studio={Uri.EscapeDataString(landing.TeacherName)}";
            return Results.Redirect($"/account/sign-in?{qs}");
        }

        // #6666 — the register path activates the Student facet before accepting (#6652); an account that
        // reaches this line signed in may hold none (a teacher-only or legacy account), and the edge would
        // otherwise open for a person with no StudentProfile. Idempotent, so a full student is untouched.
        var email = user.Email ?? user.UserName ?? string.Empty;
        var displayName = email.Contains('@') ? email[..email.IndexOf('@')] : email;
        await AccountEndpoints.ProvisionStudentForNewUserAsync(user, displayName, userManager, roleManager, activateStudent, ct);

        try
        {
            await teacherInvitations.AcceptAsync(token, PlatformActorId.From(user.Id), ct);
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
