// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Telegram.Bot;
using Telegram.Bot.Types;
using System.Text.Json;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramWebhookProcessor : ITelegramWebhookProcessor
{
    private readonly TelegramUpdateDispatcher _dispatcher;
    private readonly ITelegramBotConfigurationProvider _configProvider;

    public TelegramWebhookProcessor(
        TelegramUpdateDispatcher dispatcher,
        ITelegramBotConfigurationProvider configProvider)
    {
        _dispatcher = dispatcher;
        _configProvider = configProvider;
    }

    public async Task ProcessAsync(string webhookToken, string rawJson, CancellationToken cancellationToken)
    {
        var config = await _configProvider.GetByWebhookTokenAsync(webhookToken, cancellationToken).ConfigureAwait(false);
        if (config is null)
            return;

        Update? update;
        try
        {
            // JsonBotAPI.Options is REQUIRED — Telegram.Bot's types do not bind under default
            // System.Text.Json settings, and the failure is silent rather than loud (#3051).
            // `update_id` binds either way, so the object comes back non-null and nothing throws,
            // while `message` stays null and Type falls to Unknown. Every update then maps to
            // all-null fields, no handler's CanHandle matches, and the dispatcher runs off the end
            // of its loop — so the whole inbound Telegram surface (commands, callback buttons,
            // account linking) died without one log line, one metric, or one failed request.
            update = JsonSerializer.Deserialize<Update>(rawJson, JsonBotAPI.Options);
        }
        catch (JsonException)
        {
            return;
        }

        if (update is null)
            return;

        await _dispatcher.DispatchAsync(config.TenantId, TelegramUpdateMapper.Map(update), cancellationToken).ConfigureAwait(false);
    }
}
