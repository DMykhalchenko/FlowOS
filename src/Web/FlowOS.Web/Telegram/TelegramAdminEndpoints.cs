// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Admin;
using Microsoft.AspNetCore.Mvc;

namespace FlowOS.Web.Telegram;

internal static class TelegramAdminEndpoints
{
    internal static IEndpointRouteBuilder MapTelegramAdminEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/api/admin/telegram")
            .RequireAuthorization(TenantIntegrationAdminEndpoints.PolicyName)
            .WithTags("Telegram Admin");

        group.MapGet("/status", GetStatusAsync);
        group.MapPost("/connect", ConnectAsync);
        group.MapPost("/disconnect", DisconnectAsync);

        return endpoints;
    }

    private static async Task<IResult> GetStatusAsync(
        ClaimsPrincipal user,
        HttpRequest request,
        GetTelegramBotStatusHandler handler,
        IConfiguration configuration,
        CancellationToken ct)
    {
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
            return Results.BadRequest(new { error = "tenant.context_required" });

        var baseUrl = ResolveWebhookBaseUrl(request, configuration);
        var status = await handler.HandleAsync(new GetTelegramBotStatusQuery(tenantId, baseUrl), ct);
        return Results.Ok(status);
    }

    private static async Task<IResult> ConnectAsync(
        ClaimsPrincipal user,
        HttpRequest request,
        [FromBody] ConnectRequest body,
        ConnectTelegramBotHandler handler,
        IConfiguration configuration,
        CancellationToken ct)
    {
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
            return Results.BadRequest(new { error = "tenant.context_required" });

        if (string.IsNullOrWhiteSpace(body.BotToken))
            return Results.BadRequest(new { error = "telegram.bot.token_required" });

        var baseUrl = ResolveWebhookBaseUrl(request, configuration);
        var result = await handler.HandleAsync(new ConnectTelegramBotCommand(tenantId, body.BotToken, baseUrl), ct);

        return result.Success
            ? Results.Ok(new { result.BotUsername, result.WebhookUrl })
            : Results.UnprocessableEntity(new { error = result.Error });
    }

    private static async Task<IResult> DisconnectAsync(
        ClaimsPrincipal user,
        DisconnectTelegramBotHandler handler,
        CancellationToken ct)
    {
        if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out var tenantId))
            return Results.BadRequest(new { error = "tenant.context_required" });

        var result = await handler.HandleAsync(new DisconnectTelegramBotCommand(tenantId), ct);

        return result.Success
            ? Results.Ok()
            : Results.UnprocessableEntity(new { error = result.Error });
    }

    private static string ResolveWebhookBaseUrl(HttpRequest request, IConfiguration configuration)
    {
        var configured = configuration["Telegram:WebhookBaseUrl"];
        if (!string.IsNullOrWhiteSpace(configured))
            return configured;

        return FlowOS.Web.Presentation.PublicOrigin.Resolve(configuration, request);
    }

    internal sealed record ConnectRequest(string BotToken);
}
