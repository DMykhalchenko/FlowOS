using FlowOS.Modules.Telegram.Application;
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
            update = JsonSerializer.Deserialize<Update>(rawJson);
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
