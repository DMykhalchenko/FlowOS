// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Microsoft.AspNetCore.Http.Features;
using System.Security.Cryptography;

namespace FlowOS.Web.Telegram;

internal static class TelegramWebhookEndpoints
{
    internal static IEndpointRouteBuilder MapTelegramWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/telegram/webhook/{webhookToken}", async (
            string webhookToken,
            HttpRequest request,
            ITelegramBotConfigurationProvider configProvider,
            ITelegramWebhookProcessor processor,
            ILogger<TelegramWebhookEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            var config = await configProvider.GetByWebhookTokenAsync(webhookToken, ct);
            if (config is null)
            {
                // Return 200 OK to avoid leaking whether the token exists (Telegram security recommendation).
                return Results.Ok();
            }

            var secretHeader = request.Headers["X-Telegram-Bot-Api-Secret-Token"].FirstOrDefault();
            if (!ConstantTimeEquals(secretHeader, config.WebhookSecret))
            {
                logger.LogWarning("Telegram webhook secret mismatch for tenant {TenantId}", config.TenantId);
                return Results.Ok();
            }

            using var reader = new StreamReader(request.Body);
            var rawJson = await reader.ReadToEndAsync(ct);
            await processor.ProcessAsync(webhookToken, rawJson, ct);
            return Results.Ok();
        });

        return app;
    }

    /// <summary>Constant-time string comparison to prevent timing-based secret enumeration.</summary>
    private static bool ConstantTimeEquals(string? a, string b)
    {
        if (a is null) return false;
        var aBytes = System.Text.Encoding.UTF8.GetBytes(a);
        var bBytes = System.Text.Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(aBytes, bBytes);
    }

    private sealed class TelegramWebhookEndpointsMarker;
}
