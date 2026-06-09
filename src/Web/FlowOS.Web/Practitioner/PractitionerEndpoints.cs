using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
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
            [FromBody] DisciplineRequest request,
            IPractitionerClient client,
            CancellationToken ct) =>
        {
            var profile = await client.RemoveDisciplineAsync(
                PractitionerProfileId.From(request.ProfileId), request.Name, request.Category, ct);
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
