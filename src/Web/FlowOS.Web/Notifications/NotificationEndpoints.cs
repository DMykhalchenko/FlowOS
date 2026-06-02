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

        return app;
    }
}

internal sealed record RequestNotificationRequest(
    NotificationChannel Channel,
    string TemplateKey,
    string RecipientRef,
    string CorrelationKey);
