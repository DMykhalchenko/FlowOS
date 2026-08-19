// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Notifications;

internal static class NotificationEndpoints
{
    internal static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/notifications").RequireAuthorization();

        group.MapGet("/pending", async (
            ClaimsPrincipal user,
            GetPendingNotificationsQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var notifications = await handler.HandleAsync(new GetPendingNotificationsQuery(tenantId), ct);
            return Results.Ok(notifications);
        });

        group.MapPost("/request", async (
            [FromBody] RequestNotificationRequest request,
            ClaimsPrincipal user,
            RequestNotificationHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            // Unlike the admin sheet (which synthesizes a per-send key for its curated no-key templates,
            // #4009 review), this API has no template catalog to know which caller has a real correlation
            // identity and which does not — so it keeps requiring one explicitly, same as before the domain
            // guard was relaxed, just as a clean 400 instead of the ArgumentException the domain used to
            // throw for every caller (previously surfaced as an unhandled 500 here).
            if (string.IsNullOrWhiteSpace(request.CorrelationKey))
                return Results.BadRequest(new { error = "notification.correlation_key_required" });

            var notification = await handler.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    request.Channel,
                    request.TemplateKey,
                    request.RecipientRef,
                    request.CorrelationKey), ct);
            return Results.Created($"/notifications/{notification.Id}", notification);
        });

        group.MapGet("/unread-count", async (
            ClaimsPrincipal user,
            GetUnreadNotificationCountQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var count = await handler.HandleAsync(new GetUnreadNotificationCountQuery(tenantId), ct);
            return Results.Ok(new { count });
        });

        group.MapPost("/mark-read", async (
            ClaimsPrincipal user,
            MarkNotificationsReadHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            await handler.HandleAsync(new MarkNotificationsReadCommand(tenantId, DateTimeOffset.UtcNow), ct);
            return Results.NoContent();
        });

        group.MapGet("/preferences", async (
            [FromQuery] string recipientId,
            ClaimsPrincipal user,
            GetNotificationPreferencesQueryHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var preferences = await handler.HandleAsync(
                new GetNotificationPreferencesQuery(tenantId, recipientId), ct);
            return Results.Ok(preferences);
        });

        group.MapPut("/preferences", async (
            [FromBody] SetPreferenceRequest request,
            ClaimsPrincipal user,
            SetNotificationPreferenceHandler handler,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
                return Results.BadRequest(new { error = "tenant.context_required" });

            var preference = await handler.HandleAsync(
                new SetNotificationPreferenceCommand(
                    tenantId, request.RecipientId, request.NotificationType,
                    request.Channel, request.IsEnabled, IsMandatory: false), ct);
            return Results.Ok(preference);
        });

        return app;
    }
}

internal sealed record RequestNotificationRequest(
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);

internal sealed record SetPreferenceRequest(
    string RecipientId,
    string NotificationType,
    NotificationChannel Channel,
    bool IsEnabled);
