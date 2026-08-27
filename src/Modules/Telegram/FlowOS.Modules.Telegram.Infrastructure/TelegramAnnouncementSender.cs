// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;

namespace FlowOS.Modules.Telegram.Infrastructure;

// #4528 — resolves its target ONLY from an Active TelegramAnnouncementChannel row, and its bot's own
// TelegramBotConfig row. Neither is person-scoped, and this class must never query TelegramIdentityBinding
// or anything keyed by a person — a studio's announcement channel is a GROUP the studio owns, not
// anyone's private notification chat (see ITelegramAnnouncementSender).
internal sealed class TelegramAnnouncementSender : ITelegramAnnouncementSender
{
    private readonly TelegramDbContext _db;
    private readonly ILogger<TelegramAnnouncementSender> _logger;
    private readonly ITelegramAnnouncementTemplateResolver _templates;

    public TelegramAnnouncementSender(
        TelegramDbContext db,
        ILogger<TelegramAnnouncementSender> logger,
        ITelegramAnnouncementTemplateResolver templates)
    {
        _db = db;
        _logger = logger;
        _templates = templates;
    }

    public async Task SendAsync(
        TenantId tenantId,
        long telegramChatId,
        TelegramAnnouncementTemplateKey templateKey,
        IReadOnlyDictionary<string, string>? parameters,
        CancellationToken cancellationToken)
    {
        // The defensive existence check ITelegramAnnouncementChannelRepository documents: a caller must
        // never be able to make this sender deliver to a chat that isn't (or is no longer) a registered,
        // Active announcement channel for this tenant.
        var isRegisteredActiveChannel = await _db.TelegramAnnouncementChannels
            .AsNoTracking()
            .AnyAsync(
                c => c.TenantId == tenantId
                    && c.TelegramChatId == telegramChatId
                    && c.Status == TelegramAnnouncementChannelStatus.Active,
                cancellationToken)
            .ConfigureAwait(false);

        if (!isRegisteredActiveChannel)
        {
            _logger.LogWarning(
                "Refusing to send Telegram announcement {TemplateKey} to chat {ChatId}: not an active " +
                "announcement channel for tenant {TenantId}", templateKey, telegramChatId, tenantId);
            return;
        }

        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        if (config is null)
        {
            _logger.LogWarning("No active bot config for tenant {TenantId}; announcement suppressed", tenantId);
            return;
        }

        var text = _templates.Resolve(templateKey, config.DefaultLocale ?? "en", parameters);
        var botClient = new TelegramBotClient(config.BotToken);

        try
        {
            await botClient.SendMessage(telegramChatId, text, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Telegram announcement to chat {ChatId} for tenant {TenantId}",
                telegramChatId, tenantId);
        }
    }
}
