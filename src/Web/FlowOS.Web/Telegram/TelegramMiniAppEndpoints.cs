// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.MiniApp;

namespace FlowOS.Web.Telegram;

internal static class TelegramMiniAppEndpoints
{
    private static readonly Meter Meter = new(FlowOS.Modules.Telegram.Application.TelegramUpdateDispatcher.MeterName);
    private static readonly Counter<long> AuthCounter =
        Meter.CreateCounter<long>("flowos_telegram_miniapp_auth_total");

    internal static IEndpointRouteBuilder MapTelegramMiniAppEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/telegram/miniapp/auth", async (
            HttpRequest request,
            IssueTelegramMiniAppTokenHandler handler,
            ILogger<TelegramMiniAppEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            // TenantId is resolved server-side only from the X-Tenant-Id header.
            // It must never come from the request body or query string.
            var tenantIdHeader = request.Headers["X-Tenant-Id"].FirstOrDefault();
            if (!Guid.TryParse(tenantIdHeader, out var tenantGuid))
            {
                AuthCounter.Add(1, new KeyValuePair<string, object?>("result", "invalid_tenant"));
                return Results.Unauthorized();
            }

            var tenantId = new TenantId(tenantGuid);

            MiniAppAuthRequest? body;
            try
            {
                body = await request.ReadFromJsonAsync<MiniAppAuthRequest>(ct);
            }
            catch
            {
                AuthCounter.Add(1,
                    new KeyValuePair<string, object?>("tenant_id", tenantGuid.ToString()),
                    new KeyValuePair<string, object?>("result", "bad_request"));
                return Results.Unauthorized();
            }

            if (string.IsNullOrWhiteSpace(body?.InitData))
            {
                AuthCounter.Add(1,
                    new KeyValuePair<string, object?>("tenant_id", tenantGuid.ToString()),
                    new KeyValuePair<string, object?>("result", "invalid"));
                return Results.Unauthorized();
            }

            var result = await handler.HandleAsync(
                new IssueTelegramMiniAppTokenCommand(tenantId, body.InitData), ct);

            if (!result.IsValid)
            {
                logger.LogInformation(
                    "Mini app auth failed for tenant {TenantId} — invalid initData",
                    tenantGuid);
                AuthCounter.Add(1,
                    new KeyValuePair<string, object?>("tenant_id", tenantGuid.ToString()),
                    new KeyValuePair<string, object?>("result", "invalid"));
                // Generic 401 — never reveal why validation failed
                return Results.Unauthorized();
            }

            AuthCounter.Add(1,
                new KeyValuePair<string, object?>("tenant_id", tenantGuid.ToString()),
                new KeyValuePair<string, object?>("result", "success"));

            return Results.Ok(new MiniAppAuthResponse(result.Token!, result.IsLinked));
        });

        return app;
    }

    private sealed record MiniAppAuthRequest(string InitData);
    private sealed record MiniAppAuthResponse(string Token, bool IsLinked);
    private sealed class TelegramMiniAppEndpointsMarker;
}
