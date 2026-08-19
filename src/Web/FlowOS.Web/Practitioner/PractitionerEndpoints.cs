// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Profile;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Practitioner;

internal static class PractitionerEndpoints
{
    internal static IEndpointRouteBuilder MapPractitionerEndpoints(this IEndpointRouteBuilder app)
    {
        // Path is /api/* so the JSON endpoints do not collide with the Blazor @page routes at
        // /practitioner/* (an identical GET path raises AmbiguousMatchException — see #790).
        var group = app.MapGroup("/api/practitioner").RequireAuthorization();

        group.MapGet("/profile", async (
            ClaimsPrincipal user,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var profile = await client.GetOwnProfileAsync(actorId, ct);
            return profile is null ? Results.NotFound() : Results.Ok(profile);
        });

        group.MapPost("/profile", async (
            [FromBody] CreateProfileRequest request,
            ClaimsPrincipal user,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var profile = await client.CreateProfileAsync(actorId, request.DisplayName, ct);
            return Results.Ok(profile);
        });

        group.MapPost("/profile/activate", async (
            [FromBody] ProfileIdRequest request,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            var profile = await client.ActivateProfileAsync(PractitionerProfileId.From(request.ProfileId), ct);
            return Results.Ok(profile);
        });

        group.MapPost("/profile/disciplines", async (
            [FromBody] DisciplineRequest request,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            var profile = await client.AddDisciplineAsync(
                PractitionerProfileId.From(request.ProfileId), request.Name, request.Category, ct);
            return Results.Ok(profile);
        });

        group.MapDelete("/profile/disciplines", async (
            [FromBody] RemoveDisciplineRequest request,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            var profile = await client.RemoveDisciplineAsync(
                PractitionerProfileId.From(request.ProfileId), request.Name, ct);
            return Results.Ok(profile);
        });

        // DEC-037 — saturation/glow are self-only; PlatformActorId comes from claims, never a parameter.
        group.MapGet("/practice-qualities", async (
            ClaimsPrincipal user,
            GetPracticeQualitiesHandler handler,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var dto = await handler.HandleAsync(new GetPracticeQualitiesQuery(actorId), ct);
            return dto is null ? Results.NotFound() : Results.Ok(dto);
        });

        // Upload an avatar: store the bytes under a platform-scoped key (DEC-032 — ownership
        // mirrors the owner) with on-upload variants, then point the PERSON at it. The avatar is
        // served via GET /media/{ref} (ADR-0011 through-app; CSP img-src 'self' unchanged).
        //
        // #2681 — the ref used to be set on the PractitionerProfile, and the bytes were always written under
        // `MediaScope.ForPlatform(actorId)` anyway: the image was the person's, only the pointer was filed
        // under a role. The route stays (it is the practitioner's own avatar surface) but it now writes the
        // one face, so a teacher no longer grows a second one that /me/profile cannot see. The response is
        // the ref itself rather than the profile DTO, which no longer carries an avatar to return.
        group.MapPost("/profile/avatar", async (
            IFormFile? file,
            ClaimsPrincipal user,
            IPersonAvatarClient avatars,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });
            if (file is null)
                return Results.BadRequest(new { error = "media.upload_file_required" });

            await using var stream = file.OpenReadStream();
            var avatarRef = await avatars.SetAsync(actorId, file.ContentType, stream, ct);
            return Results.Ok(new AvatarResponse(avatarRef));
        }).DisableAntiforgery();

        group.MapPost("/gallery", async (
            IFormFile? file,
            ClaimsPrincipal user,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });
            if (file is null)
                return Results.BadRequest(new { error = "media.upload_file_required" });

            using var stream = file.OpenReadStream();
            var profile = await client.AddGalleryItemAsync(actorId, file.ContentType, stream, file.Length, ct);
            return Results.Ok(profile);
        }).DisableAntiforgery();

        group.MapDelete("/gallery/{itemRef}", async (
            string itemRef,
            ClaimsPrincipal user,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var profile = await client.RemoveGalleryItemAsync(actorId, itemRef, ct);
            return Results.Ok(profile);
        });

        group.MapDelete("/profile/avatar", async (
            ClaimsPrincipal user,
            IPersonAvatarClient avatars,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            await avatars.ClearAsync(actorId, ct);
            return Results.Ok(new AvatarResponse(null));
        });

        return app;
    }

    private static bool TryGetActorId(ClaimsPrincipal user, out PlatformActorId actorId)
    {
        var value = user.FindFirst(FlowClaimTypes.PlatformActorId)?.Value;
        if (value is not null && Guid.TryParse(value, out var guid))
        {
            actorId = new PlatformActorId(guid);
            return true;
        }

        actorId = default;
        return false;
    }
}

// The person's face, as the avatar routes now report it (#2681) — the profile DTO no longer carries one.
internal sealed record AvatarResponse(string? AvatarRef);

internal sealed record CreateProfileRequest(string DisplayName);
internal sealed record ProfileIdRequest(Guid ProfileId);
internal sealed record DisciplineRequest(Guid ProfileId, string Name, string Category);
internal sealed record RemoveDisciplineRequest(Guid ProfileId, string Name);
