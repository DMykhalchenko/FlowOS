using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramNotificationSender : INotificationSender
{
    private readonly TelegramDbContext _db;
    private readonly ILogger<TelegramNotificationSender> _logger;
    private readonly ITelegramMessageTemplateResolver _templates;

    public TelegramNotificationSender(
        TelegramDbContext db,
        ILogger<TelegramNotificationSender> logger,
        ITelegramMessageTemplateResolver templates)
    {
        _db = db;
        _logger = logger;
        _templates = templates;
    }

    public async Task SendAsync(
        TenantId tenantId,
        long chatId,
        string templateKey,
        string locale,
        CancellationToken cancellationToken)
    {
        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        if (config is null)
        {
            _logger.LogWarning("No active bot config for tenant {TenantId}; notification suppressed", tenantId);
            return;
        }

        var text = _templates.Resolve(templateKey, locale);
        var botClient = new TelegramBotClient(config.BotToken);

        try
        {
            await botClient.SendMessage(chatId, text, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Telegram notification to chat {ChatId} for tenant {TenantId}",
                chatId, tenantId);
        }
    }
}
