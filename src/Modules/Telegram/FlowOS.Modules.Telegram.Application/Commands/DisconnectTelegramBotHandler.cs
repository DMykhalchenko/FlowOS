// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed class DisconnectTelegramBotHandler
{
    private readonly ITelegramBotApiPort _botApi;
    private readonly ITelegramBotConfigRepository _configs;
    private readonly ILogger<DisconnectTelegramBotHandler> _logger;

    public DisconnectTelegramBotHandler(
        ITelegramBotApiPort botApi,
        ITelegramBotConfigRepository configs,
        ILogger<DisconnectTelegramBotHandler> logger)
    {
        _botApi = botApi;
        _configs = configs;
        _logger = logger;
    }

    public async Task<DisconnectTelegramBotResult> HandleAsync(
        DisconnectTelegramBotCommand command,
        CancellationToken cancellationToken)
    {
        var config = await _configs.FindByTenantAsync(command.TenantId, cancellationToken);
        if (config is null)
            return new DisconnectTelegramBotResult(false, "telegram.bot.not_configured");

        try
        {
            await _botApi.DeregisterWebhookAsync(config.BotToken, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Webhook deregistration failed for tenant {TenantId} — proceeding with local disable", command.TenantId);
        }

        config.Disable(DateTimeOffset.UtcNow);
        await _configs.SaveAsync(cancellationToken);

        _logger.LogInformation("Telegram bot disconnected for tenant {TenantId}", command.TenantId);
        return new DisconnectTelegramBotResult(true, null);
    }
}
