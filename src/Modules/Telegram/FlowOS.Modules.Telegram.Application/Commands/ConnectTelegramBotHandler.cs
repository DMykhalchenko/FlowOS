// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Application.Commands;

public sealed class ConnectTelegramBotHandler
{
    // What the bot's profile says. Kept here rather than in a resource file because it is one
    // string with no per-tenant variation yet; when studios can word their own, it moves.
    // Both branches read these, so neither can drift from the other by editing one call site.
    private const string BotLocale = "uk";

    private const string BotDescription =
        "Нагадування про заняття, ваші записи та підтвердження — від вашої студії у FlowOS.";

    private readonly ITelegramBotApiPort _botApi;
    private readonly ITelegramBotConfigRepository _configs;
    private readonly IEnumerable<ITelegramUpdateHandler> _handlers;
    private readonly ILogger<ConnectTelegramBotHandler> _logger;

    public ConnectTelegramBotHandler(
        ITelegramBotApiPort botApi,
        ITelegramBotConfigRepository configs,
        IEnumerable<ITelegramUpdateHandler> handlers,
        ILogger<ConnectTelegramBotHandler> logger)
    {
        _botApi = botApi;
        _configs = configs;
        _handlers = handlers;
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

        // Derived from the handlers that are actually registered, never from a list maintained
        // beside them — that is what keeps "advertised" and "implemented" from drifting apart
        // (#3053). A handler with no Command is callback-only and correctly absent here.
        var commands = _handlers
            .Select(h => h.Command)
            .Where(c => c is not null)
            .Select(c => new TelegramCommandListing(c!.Command, c.Description))
            .OrderBy(c => c.Command, StringComparer.Ordinal)
            .ToList();

        // Tenant-scoped: the Mini App reads the studio from ?t=, and a bundle launched without it
        // shows a misconfigured screen. See docs/ui/pages/telegram-miniapp/spec.md.
        var miniAppUrl = $"{command.WebhookBaseUrl.TrimEnd('/')}/telegram-miniapp/?t={command.TenantId.Value}";

        try
        {
            await _botApi.PublishBotPresentationAsync(
                command.BotToken, commands, BotDescription, miniAppUrl, cancellationToken);
        }
        catch (Exception ex)
        {
            // Non-fatal by design: the bot can receive and answer everything without a menu. It
            // just looks bare, which is a smaller failure than refusing a connection that works.
            // Logged rather than swallowed — silence here is what let the blank profile survive.
            _logger.LogWarning(ex,
                "Telegram bot presentation could not be published for tenant {TenantId}; the bot is connected but its command menu, description and Mini App button are unset",
                command.TenantId);
        }

        var now = DateTimeOffset.UtcNow;
        var existing = await _configs.FindByTenantAsync(command.TenantId, cancellationToken);

        if (existing is not null)
        {
            existing.Reconnect(
                command.BotToken, webhookToken, webhookSecret, BotLocale,
                [.. commands.Select(c => c.Command)], now);
        }
        else
        {
            var config = TelegramBotConfig.Create(
                command.TenantId, webhookToken, webhookSecret, command.BotToken, BotLocale,
                [.. commands.Select(c => c.Command)], now);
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
