// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Application.Queries;

public sealed record GetTelegramBotStatusQuery(TenantId TenantId, string WebhookBaseUrl);

public sealed record TelegramBotStatusDto(
    bool IsConnected,
    string? BotUsername,
    string? WebhookUrl,
    string Status);

public sealed class GetTelegramBotStatusHandler
{
    private readonly ITelegramBotConfigRepository _configs;
    private readonly ITelegramBotApiPort _botApi;
    private readonly ILogger<GetTelegramBotStatusHandler> _logger;

    public GetTelegramBotStatusHandler(
        ITelegramBotConfigRepository configs,
        ITelegramBotApiPort botApi,
        ILogger<GetTelegramBotStatusHandler> logger)
    {
        _configs = configs;
        _botApi = botApi;
        _logger = logger;
    }

    public async Task<TelegramBotStatusDto> HandleAsync(
        GetTelegramBotStatusQuery query,
        CancellationToken cancellationToken)
    {
        var config = await _configs.FindByTenantAsync(query.TenantId, cancellationToken);

        if (config is null || !config.IsEnabled)
            return new TelegramBotStatusDto(false, null, null, "NotConfigured");

        var webhookUrl = $"{query.WebhookBaseUrl.TrimEnd('/')}/telegram/webhook/{config.WebhookToken}";

        TelegramBotInfo? botInfo = null;
        try
        {
            botInfo = await _botApi.ValidateBotTokenAsync(config.BotToken, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to probe bot status for tenant {TenantId}", query.TenantId);
        }

        var status = botInfo is not null ? "Connected" : "Error";
        return new TelegramBotStatusDto(true, botInfo?.Username, webhookUrl, status);
    }
}
