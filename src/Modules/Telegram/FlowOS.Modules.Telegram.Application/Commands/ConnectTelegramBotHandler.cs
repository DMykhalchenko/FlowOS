using System.Security.Cryptography;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed class ConnectTelegramBotHandler
{
    private readonly ITelegramBotApiPort _botApi;
    private readonly ITelegramBotConfigRepository _configs;
    private readonly ILogger<ConnectTelegramBotHandler> _logger;

    public ConnectTelegramBotHandler(
        ITelegramBotApiPort botApi,
        ITelegramBotConfigRepository configs,
        ILogger<ConnectTelegramBotHandler> logger)
    {
        _botApi = botApi;
        _configs = configs;
        _logger = logger;
    }

    public async Task<ConnectTelegramBotResult> HandleAsync(
        ConnectTelegramBotCommand command,
        CancellationToken cancellationToken)
    {
        var botInfo = await _botApi.ValidateBotTokenAsync(command.BotToken, cancellationToken);
        if (botInfo is null)
        {
            _logger.LogWarning("Telegram bot token validation failed for tenant {TenantId}", command.TenantId);
            return new ConnectTelegramBotResult(false, null, null, "telegram.bot.invalid_token");
        }

        var webhookToken = GenerateWebhookToken();
        var webhookSecret = GenerateWebhookSecret();
        var webhookUrl = $"{command.WebhookBaseUrl.TrimEnd('/')}/telegram/webhook/{webhookToken}";

        try
        {
            await _botApi.RegisterWebhookAsync(command.BotToken, webhookUrl, webhookSecret, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Webhook registration failed for tenant {TenantId}", command.TenantId);
            return new ConnectTelegramBotResult(false, null, null, "telegram.bot.webhook_registration_failed");
        }

        var now = DateTimeOffset.UtcNow;
        var existing = await _configs.FindByTenantAsync(command.TenantId, cancellationToken);

        if (existing is not null)
        {
            existing.Reconnect(command.BotToken, webhookToken, webhookSecret, now);
        }
        else
        {
            var config = TelegramBotConfig.Create(
                command.TenantId, webhookToken, webhookSecret, command.BotToken, "en", [], now);
            await _configs.AddAsync(config, cancellationToken);
        }

        await _configs.SaveAsync(cancellationToken);

        _logger.LogInformation("Telegram bot connected for tenant {TenantId}, bot @{BotUsername}", command.TenantId, botInfo.Username);
        return new ConnectTelegramBotResult(true, botInfo.Username, webhookUrl, null);
    }

    private static string GenerateWebhookToken() =>
        Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static string GenerateWebhookSecret() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
}
