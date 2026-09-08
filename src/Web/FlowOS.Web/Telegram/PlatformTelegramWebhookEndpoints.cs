// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.BuildingBlocks.Application.Errors;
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

            try
            {
                await processor.ProcessAsync(rawJson, ct);
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                // #5417 — 200, for the same reason every refusal above is 200, and this is the case that
                // reason could not reach on its own. A domain error is DETERMINISTIC: redelivering the
                // identical update produces the identical throw. Answering anything else asks Telegram to
                // retry forever, and because it delivers IN ORDER that one update then blocks every
                // later one — from everyone. Production sat exactly there: pending stuck at 1, five
                // sign-in codes issued and none claimed, no /start reaching the bot at all.
                //
                // Without this catch the exception escapes into DomainProblemDetailsMiddleware, which
                // correctly turns domain errors into RFC 7807 for API callers and maps an unmapped code
                // to 422. For a webhook, whose caller is a retry machine that reads only the status,
                // "422 with a helpful body" means "hold the line forever".
                //
                // Infrastructure failures are deliberately NOT caught: a database that is briefly down
                // SHOULD have the update redelivered, and that is what a bubbling exception buys.
                logger.LogWarning(
                    ex, "A platform Telegram update could not be processed and will not be retried");
            }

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
