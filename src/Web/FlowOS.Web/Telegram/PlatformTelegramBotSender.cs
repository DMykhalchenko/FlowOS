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
        => SendCoreAsync(chatId, text, ContactKeyboard(), cancellationToken);

    /// Extracted so a test can serialize it and read what Telegram is actually asked for — the object's
    /// own properties are not the contract, the payload is.
    ///
    /// The first live run produced a message with no visible button, and this extraction was written
    /// expecting to find the cause here. It did not: the payload carries `request_contact: true`, and the
    /// previous inline construction serialized BYTE-IDENTICALLY. Kept anyway, because the measurement is
    /// worth having permanently — but the comment says what was measured rather than what was assumed.
    internal static ReplyKeyboardMarkup ContactKeyboard()
        => new(new[] { new[] { KeyboardButton.WithRequestContact(PlatformTelegramReplies.ShareContactButton) } })
        {
            ResizeKeyboard = true,

            // NOT one-time. Telegram hides a one-time keyboard as soon as the person sends ANY message,
            // not only when they press its button — and on the first live run that is exactly what
            // happened: the keyboard arrived, a second `/start` went out moments later, and by the time
            // anyone looked the chat had a plain letter-keyboard and no button. This bot's whole purpose
            // is that one button, so it stays until it is used.
            OneTimeKeyboard = false,
        };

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
