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

            var notification = await handler.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    request.Channel,
                    request.TemplateKey,
                    request.RecipientRef,
                    request.CorrelationKey,
                    ChannelConfigured: true,
                    DuplicateRequest: false), ct);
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
