// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Telegram;

/// #4823 / ADR-0005 — "Webhook path does not carry a tenant token." That is the visible difference from
/// `/telegram/webhook/{webhookToken}`: there the path segment RESOLVES a tenant, here it only
/// authenticates, because there is no tenant to resolve.
internal static class PlatformTelegramWebhookEndpoints
{
    internal static IEndpointRouteBuilder MapPlatformTelegramWebhookEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/telegram/platform-webhook/{webhookToken}", async (
            string webhookToken,
            HttpRequest request,
            IOptions<PlatformTelegramBotOptions> options,
            IPlatformTelegramWebhookProcessor processor,
            ILogger<PlatformTelegramWebhookEndpointsMarker> logger,
            CancellationToken ct) =>
        {
            var config = options.Value;

            // Every refusal below answers 200. Telegram retries anything else, so a wrong token would be
            // redelivered forever, and a differing status would also tell a prober which half was wrong —
            // the same reasoning the per-tenant webhook already states.
            if (!config.IsConfigured)
                return Results.Ok();

            if (!ConstantTimeEquals(webhookToken, config.WebhookToken))
            {
                // Logged, unlike the 200 it returns: an operator who registered the webhook with the
                // wrong path segment otherwise has a bot that is completely and silently dead, with
                // nothing to distinguish it from "nobody is messaging the bot".
                logger.LogWarning("Platform Telegram webhook called with an unknown path token");
                return Results.Ok();
            }

            var secretHeader = request.Headers["X-Telegram-Bot-Api-Secret-Token"].FirstOrDefault();
            if (!ConstantTimeEquals(secretHeader, config.WebhookSecret))
            {
                logger.LogWarning("Platform Telegram webhook secret mismatch");
                return Results.Ok();
            }

            using var reader = new StreamReader(request.Body);
            var rawJson = await reader.ReadToEndAsync(ct);
            await processor.ProcessAsync(rawJson, ct);
            return Results.Ok();
        }).AllowAnonymous();

        return app;
    }

    // Both sides are hashed first so the comparison is over equal-length inputs whatever was sent:
    // `FixedTimeEquals` returns false immediately for differing lengths (it does NOT throw — an earlier
    // draft of this comment said it did), and that early exit is itself timing-visible. The per-tenant
    // webhook compares without hashing; this is deliberately the stricter of the two, not a copy of it.
    private static bool ConstantTimeEquals(string? a, string? b)
    {
        if (a is null || b is null)
            return false;

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(a)),
            SHA256.HashData(Encoding.UTF8.GetBytes(b)));
    }

    private sealed class PlatformTelegramWebhookEndpointsMarker;
}
