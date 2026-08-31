// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace FlowOS.Web.Telegram;

/// #4823 — outbound for the platform bot. Separate from `INotificationSender`, which resolves a tenant's
/// bot token from `TelegramBotConfig`: there is no tenant here, and the token comes from configuration
/// (ADR-0005 — "FlowOS-operated, single instance").
public interface IPlatformTelegramBotSender
{
    Task SendAsync(long chatId, string text, CancellationToken cancellationToken);

    /// <summary>Sends <paramref name="text"/> with a one-button keyboard that asks for the person's
    /// contact. This is the ONLY way a bot can obtain a phone number Telegram vouches for — there is no
    /// API to read it, and `WebApp.requestContact()` returns it to the bot, never to the caller (#4513).</summary>
    Task SendRequestContactAsync(long chatId, string text, CancellationToken cancellationToken);
}

internal sealed class PlatformTelegramBotSender : IPlatformTelegramBotSender
{
    private readonly PlatformTelegramBotOptions _options;
    private readonly ILogger<PlatformTelegramBotSender> _logger;

    public PlatformTelegramBotSender(
        IOptions<PlatformTelegramBotOptions> options,
        ILogger<PlatformTelegramBotSender> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public Task SendAsync(long chatId, string text, CancellationToken cancellationToken)
        => SendCoreAsync(chatId, text, replyMarkup: null, cancellationToken);

    public Task SendRequestContactAsync(long chatId, string text, CancellationToken cancellationToken)
        => SendCoreAsync(
            chatId,
            text,
            new ReplyKeyboardMarkup(new KeyboardButton(PlatformTelegramReplies.ShareContactButton) { RequestContact = true })
            {
                ResizeKeyboard = true,
                OneTimeKeyboard = true,
            },
            cancellationToken);

    private async Task SendCoreAsync(
        long chatId, string text, ReplyMarkup? replyMarkup, CancellationToken cancellationToken)
    {
        if (!_options.IsConfigured)
        {
            // Off, not broken. Every stand is in this state until an operator sets the token, and a
            // request path must not throw because of it.
            _logger.LogDebug("Platform Telegram bot is not configured — message to chat {ChatId} not sent", chatId);
            return;
        }

        try
        {
            var bot = new TelegramBotClient(_options.BotToken!);
            await bot.SendMessage(chatId, text, replyMarkup: replyMarkup, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // A failed reply must not fail the webhook: Telegram retries anything not answered 200, and a
            // redelivery would re-run a verification that already succeeded.
            _logger.LogWarning(ex, "Platform Telegram bot could not send to chat {ChatId}", chatId);
        }
    }
}
