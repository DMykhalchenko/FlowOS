// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;

namespace FlowOS.Modules.Telegram.Infrastructure;

/// #4823 — the platform bot's update pipeline. Deliberately NOT `TelegramUpdateDispatcher`: that one is
/// built around a `TenantId` it threads into every handler, a dedup store keyed by tenant, and per-tenant
/// metrics. The platform bot has no tenant to key any of that by (ADR-0005, DEC-101).
///
/// It is also much smaller, and honestly so: this bot answers two kinds of update — a `/start` carrying a
/// deep-link code, and a shared contact. It sends no notifications and runs no commands, so it needs
/// neither the template resolver nor the command registry.
///
/// One behaviour is copied on purpose: **the first matching handler wins and the rest are skipped**,
/// exactly as `TelegramUpdateDispatcher` does. Two pipelines that disagree about that would be a trap for
/// whoever next writes a handler and reasons from the other one (#4788 was nearly bitten by the rule in
/// the other direction).
public interface IPlatformTelegramWebhookProcessor
{
    Task ProcessAsync(string rawJson, CancellationToken cancellationToken);
}

internal sealed class PlatformTelegramWebhookProcessor : IPlatformTelegramWebhookProcessor
{
    private readonly IEnumerable<IPlatformTelegramUpdateHandler> _handlers;
    private readonly ILogger<PlatformTelegramWebhookProcessor> _logger;

    public PlatformTelegramWebhookProcessor(
        IEnumerable<IPlatformTelegramUpdateHandler> handlers,
        ILogger<PlatformTelegramWebhookProcessor> logger)
    {
        _handlers = handlers;
        _logger = logger;
    }

    public async Task ProcessAsync(string rawJson, CancellationToken cancellationToken)
    {
        Update? update;
        try
        {
            update = JsonSerializer.Deserialize<Update>(rawJson, JsonBotAPI.Options);
        }
        catch (JsonException ex)
        {
            // Telegram retries anything that is not answered 200, so a malformed body must not throw out
            // of the endpoint — it would be redelivered forever.
            _logger.LogWarning(ex, "Platform Telegram webhook received a body that is not an Update");
            return;
        }

        if (update is null)
            return;

        var mapped = TelegramUpdateMapper.Map(update);

        foreach (var handler in _handlers)
        {
            if (!handler.CanHandle(mapped))
                continue;

            await handler.HandleAsync(mapped, cancellationToken).ConfigureAwait(false);
            return;
        }

        // #3051's lesson, applied here rather than rediscovered: a bare `return` is "indistinguishable
        // from success at every observable layer", which is how a deserialization defect once took the
        // whole inbound Telegram surface offline unnoticed. The commonest real case is a person who finds
        // the bot in search and presses START — a bare /start this handler set does not claim.
        _logger.LogInformation(
            "Platform Telegram update {UpdateId} of type {UpdateType} was claimed by no handler",
            mapped.UpdateId, mapped.UpdateType);
    }
}
