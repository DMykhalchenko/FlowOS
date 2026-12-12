// SPDX-License-Identifier: Apache-2.0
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

    public async Task<TelegramSendResult> SendAsync(
        TenantId tenantId,
        long chatId,
        string templateKey,
        string? userLocale,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? parameters = null,
        IReadOnlyList<TelegramButton>? buttons = null)
    {
        TelegramButton.EnsureWithinLimit(buttons);

        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        if (config is null)
        {
            _logger.LogWarning("No active bot config for tenant {TenantId}; notification suppressed", tenantId);
            return new TelegramSendResult(false, null);
        }

        var locale = !string.IsNullOrWhiteSpace(userLocale) ? userLocale : (config.DefaultLocale ?? "en");
        var text = _templates.Resolve(templateKey, locale, parameters);
        if (text is null)
        {
            _logger.LogWarning("No Telegram template registered for key {TemplateKey}; notification not sent", templateKey);
            return new TelegramSendResult(false, null);
        }

        var markup = InlineButtonRow.Build(buttons, label => _templates.Resolve(label, locale));
        if (buttons is { Count: > 0 } && markup is null)
        {
            _logger.LogWarning("A button of {TemplateKey} has no label text for locale {Locale}; notification not sent", templateKey, locale);
            return new TelegramSendResult(false, null);
        }

        var botClient = new TelegramBotClient(config.BotToken);

        try
        {
            var sent = await botClient.SendMessage(chatId, text, replyMarkup: markup, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            return new TelegramSendResult(true, sent.Id.ToString());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Telegram notification to chat {ChatId} for tenant {TenantId}",
                chatId, tenantId);
            return new TelegramSendResult(false, null);
        }
    }
}
