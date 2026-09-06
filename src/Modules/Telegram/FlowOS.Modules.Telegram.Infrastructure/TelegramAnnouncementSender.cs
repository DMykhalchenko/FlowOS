// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Exceptions;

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
    private readonly Func<string, ITelegramBotClient> _botClientFactory;

    // #5197: the optional factory is the same seam TelegramWebhookHealthCheck already uses in this
    // module, for the same reason and with the same default — production resolves the identical
    // constructor and gets the real client, so nothing about the running system changes.
    //
    // Why it was needed: the test that proves this class never queries TelegramIdentityBinding had no
    // way to stop the outbound call, so it RACED it with a 2-second deadline. That made a DB-only
    // assertion depend on wall-clock timing — and the cancellation lands on the EF queries above, which
    // are outside the try/catch, so a slow machine turns the test into an OperationCanceledException
    // error rather than a failed assertion. It reddened once on CI against a PR that touched no
    // Telegram code at all.
    public TelegramAnnouncementSender(
        TelegramDbContext db,
        ILogger<TelegramAnnouncementSender> logger,
        ITelegramAnnouncementTemplateResolver templates,
        Func<string, ITelegramBotClient>? botClientFactory = null)
    {
        _db = db;
        _logger = logger;
        _templates = templates;
        _botClientFactory = botClientFactory ?? (token => new TelegramBotClient(token));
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
        var botClient = _botClientFactory(config.BotToken);

        try
        {
            await botClient.SendMessage(telegramChatId, text, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        // #4599 — a per-chat 429 used to be caught by the generic handler below, logged, and dropped: the
        // studio saw a burst, we saw nothing. Telegram's own RetryAfter names how long it wants us to wait,
        // so ONE bounded retry turns "silently lost" into "delivered a few seconds late" for the ordinary
        // case; a MaxRetryAfterWait cap keeps a large value from stalling this drain message indefinitely
        // (the row is still safe to retry on a later drain — OutboxDrainer's normal failure path).
        catch (ApiRequestException ex) when (ex.ErrorCode == 429 && ex.Parameters?.RetryAfter is > 0)
        {
            var wait = TimeSpan.FromSeconds(Math.Min(ex.Parameters!.RetryAfter!.Value, MaxRetryAfterWaitSeconds));

            _logger.LogWarning(
                "Telegram rate-limited announcement to chat {ChatId} for tenant {TenantId}; retrying once after {Wait}",
                telegramChatId, tenantId, wait);

            await Task.Delay(wait, cancellationToken).ConfigureAwait(false);

            try
            {
                await botClient.SendMessage(telegramChatId, text, cancellationToken: cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception retryEx)
            {
                _logger.LogError(retryEx,
                    "Failed to send Telegram announcement to chat {ChatId} for tenant {TenantId} after one rate-limit retry",
                    telegramChatId, tenantId);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send Telegram announcement to chat {ChatId} for tenant {TenantId}",
                telegramChatId, tenantId);
        }
    }

    private const int MaxRetryAfterWaitSeconds = 30;
}
