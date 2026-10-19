// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Infrastructure.WebPush;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Notifications;

// #7455 — the Web seam the service worker's push subscription flows through: the public VAPID key the browser needs to subscribe, and the
// POST that records the subscription (SubscribePush, #7454). The actor is the signed-in person from the session, never a field.
internal static class PushEndpoints
{
    public sealed record PushSubscriptionRequest(string Endpoint, string P256dh, string Auth, string? Device);

    public static IEndpointRouteBuilder MapPushEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/push").RequireAuthorization();

        // The VAPID PUBLIC key — safe to hand the browser (it is the application-server key the subscription is bound to). Null/empty means
        // the channel is not configured; the client then shows nothing and does not try to subscribe.
        group.MapGet("/key", (IOptions<WebPushOptions> options) =>
        {
            var key = options.Value.PublicKey;
            return string.IsNullOrWhiteSpace(key) ? Results.NoContent() : Results.Ok(new { key });
        });

        group.MapPost("/subscribe", async (
            PushSubscriptionRequest request,
            ClaimsPrincipal user,
            SubscribePushHandler handler,
            CancellationToken ct) =>
        {
            if (!TryGetActorId(user, out var actorId))
                return Results.BadRequest(new { error = "push.actor_id_required" });

            if (string.IsNullOrWhiteSpace(request.Endpoint) || string.IsNullOrWhiteSpace(request.P256dh) || string.IsNullOrWhiteSpace(request.Auth))
                return Results.BadRequest(new { error = "push.subscription_incomplete" });

            await handler.HandleAsync(
                new SubscribePushCommand(actorId, request.Endpoint, request.P256dh, request.Auth, request.Device), ct);
            return Results.NoContent();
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
