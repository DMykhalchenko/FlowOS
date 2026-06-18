using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Media;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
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
        // mirrors the owner) with on-upload variants, then set the MediaRef on the profile. The
        // avatar is served via GET /media/{ref} (ADR-0011 through-app; CSP img-src 'self' unchanged).
        group.MapPost("/profile/avatar", async (
            IFormFile? file,
            ClaimsPrincipal user,
            MediaUploadService uploads,
            SetPractitionerAvatarHandler handler,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });
            if (file is null)
                return Results.BadRequest(new { error = "media.upload_file_required" });

            using var buffer = new MemoryStream();
            await file.CopyToAsync(buffer, ct);

            var avatar = await uploads.UploadAsync(
                new MediaContent(buffer.ToArray(), file.ContentType), MediaScope.ForPlatform(actorId), ct);
            var profile = await handler.HandleAsync(new SetPractitionerAvatarCommand(actorId, avatar), ct);
            return Results.Ok(profile);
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
            ClearPractitionerAvatarHandler handler,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var profile = await handler.HandleAsync(new ClearPractitionerAvatarCommand(actorId), ct);
            return Results.Ok(profile);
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

internal sealed record CreateProfileRequest(string DisplayName);
internal sealed record ProfileIdRequest(Guid ProfileId);
internal sealed record DisciplineRequest(Guid ProfileId, string Name, string Category);
internal sealed record RemoveDisciplineRequest(Guid ProfileId, string Name);
