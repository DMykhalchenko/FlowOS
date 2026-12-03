// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;

namespace FlowOS.Web.Practitioner;

internal static class TrustLedgerEndpoints
{
    internal static IEndpointRouteBuilder MapTrustLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        // /api/* prefix avoids colliding with the Blazor @page "/practitioner/trust" route (#790).
        var group = app.MapGroup("/api/practitioner/trust").RequireAuthorization();

        group.MapGet("/", async (
            ClaimsPrincipal user,
            ITrustLedgerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var ledger = await client.GetOwnLedgerAsync(actorId, ct);
            return ledger is null ? Results.NotFound() : Results.Ok(ledger);
        });

        // §7 DEC-041 — per-role/edge-kind projection; self-only (RequireAuthorization + TryGetActorId).
        group.MapGet("/by-role", async (
            ClaimsPrincipal user,
            ITrustLedgerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var breakdown = await client.GetTrustByRoleAsync(actorId, ct);
            return Results.Ok(breakdown);
        });

        // §7 — entries endpoint is owner-only; authorization required above.
        group.MapGet("/entries", async (
            ClaimsPrincipal user,
            ITrustLedgerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var entries = await client.GetOwnEntriesAsync(actorId, ct);
            return Results.Ok(entries);
        });

        group.MapPost("/open", async (
            ClaimsPrincipal user,
            ITrustLedgerClient client,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "practitioner.actor_id_required" });

            var ledger = await client.OpenLedgerAsync(actorId, ct);
            return Results.Ok(ledger);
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
