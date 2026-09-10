// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Web.Components;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Practitioner;

internal static class CollaborationEndpoints
{
    internal static IEndpointRouteBuilder MapCollaborationEndpoints(this IEndpointRouteBuilder app)
    {
        // /api/* prefix avoids colliding with the Blazor @page "/practitioner/collaborations" route (#790).
        var group = app.MapGroup("/api/practitioner/collaborations").RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var list = await client.GetOwnCollaborationsAsync(actorId, ct);
            return Results.Ok(list);
        });

        group.MapPost("/{id:guid}/accept", async (
            Guid id,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.AcceptAsync(CollaborationId.From(id), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/decline", async (
            Guid id,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.DeclineAsync(CollaborationId.From(id), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/withdraw", async (
            Guid id,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.WithdrawAsync(CollaborationId.From(id), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/pause", async (
            Guid id,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.PauseAsync(CollaborationId.From(id), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/resume", async (
            Guid id,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.ResumeAsync(CollaborationId.From(id), ct);
            return Results.Ok(result);
        });

        // #5505 — the acting party comes from the CALLER'S OWN CLAIMS, never from the request body, and the
        // aggregate refuses one that is neither the practitioner nor the studio. Before this, the id was the
        // whole authorization: any signed-in identity that could name a collaboration could end it.
        group.MapPost("/{id:guid}/end", async (
            Guid id,
            [FromBody] EndCollaborationRequest request,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.EndAsync(
                CollaborationId.From(id), request.ReasonCode, CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/poruka", async (
            Guid id,
            [FromBody] GrantPorukaRequest request,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.GrantPorukaAsync(CollaborationId.From(id), request.IsEmergingTalent, ct);
            return Results.Ok(result);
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

internal sealed record EndCollaborationRequest(string ReasonCode);
internal sealed record GrantPorukaRequest(bool IsEmergingTalent);
