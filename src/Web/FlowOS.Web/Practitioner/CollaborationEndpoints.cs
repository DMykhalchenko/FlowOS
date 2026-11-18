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
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.AcceptAsync(CollaborationId.From(id), CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/decline", async (
            Guid id,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.DeclineAsync(CollaborationId.From(id), CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/withdraw", async (
            Guid id,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.WithdrawAsync(CollaborationId.From(id), CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/pause", async (
            Guid id,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.PauseAsync(CollaborationId.From(id), CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        group.MapPost("/{id:guid}/resume", async (
            Guid id,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.ResumeAsync(CollaborationId.From(id), CollaborationPartyResolver.From(user), ct);
            return Results.Ok(result);
        });

        // THE ACTING PARTY COMES FROM THE CALLER'S OWN CLAIMS on every route in this group, never from the
        // request body, and the aggregate refuses one that is neither the practitioner nor the studio —
        // then refuses a party this particular transition does not belong to. #5505 did `end`; #5544 did
        // the other six. Before that, the id was the whole authorization: any signed-in identity that
        // could name a collaboration could accept, decline, withdraw, pause, resume or endorse it.
        group.MapPost("/{id:guid}/end", async (
            Guid id,
            [FromBody] EndCollaborationRequest request,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            try
            {
                var result = await client.EndAsync(
                    CollaborationId.From(id), request.ReasonCode, CollaborationPartyResolver.From(user), ct);
                return Results.Ok(result);
            }
            catch (CollaborationEndHasFutureClassesException ex)
            {
                return Results.Conflict(new { error = ex.Message, futureClasses = ex.FutureClasses });
            }
        });

        // Порука is the studio's own endorsement and lands in an APPEND-ONLY trust ledger (DEC-020), so a
        // wrongly-written entry is not removable, only compensable — this route's guard is the one on the
        // group that cannot be undone by re-running the transition the other way.
        group.MapPost("/{id:guid}/poruka", async (
            Guid id,
            [FromBody] GrantPorukaRequest request,
            ClaimsPrincipal user,
            ICollaborationClient client,
            CancellationToken ct) =>
        {
            var result = await client.GrantPorukaAsync(
                CollaborationId.From(id), request.IsEmergingTalent, CollaborationPartyResolver.From(user), ct);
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
