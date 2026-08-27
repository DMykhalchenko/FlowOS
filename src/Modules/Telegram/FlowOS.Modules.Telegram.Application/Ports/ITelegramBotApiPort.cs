// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramBotApiPort
{
    Task<TelegramBotInfo?> ValidateBotTokenAsync(string botToken, CancellationToken cancellationToken);
    Task RegisterWebhookAsync(string botToken, string webhookUrl, string webhookSecret, CancellationToken cancellationToken);
    Task DeregisterWebhookAsync(string botToken, CancellationToken cancellationToken);

    /// <summary>
    /// Publishes the bot's presentation to Telegram: the command menu, the profile description,
    /// and — when <paramref name="miniAppUrl"/> is given — a web_app menu button that launches the
    /// Mini App instead of showing the command list (#3053).
    /// </summary>
    /// <remarks>
    /// Separate from webhook registration on purpose. A webhook that fails to register means the
    /// bot cannot receive anything, so connecting must fail. Presentation failing means the bot
    /// works but looks bare — worth reporting, not worth refusing the connection over.
    /// </remarks>
    Task PublishBotPresentationAsync(
        string botToken,
        IReadOnlyList<TelegramCommandListing> commands,
        string description,
        string? miniAppUrl,
        CancellationToken cancellationToken);

    // #4527 — the live check a /confirm handler needs: a TelegramGroupLinkCode proves its holder is a
    // tenant HOST, but proves nothing about the GROUP — that half only Telegram itself can answer.
    // Null means "could not determine" (the bot is not in the chat, the API call failed, the user has
    // never been seen in it) and must be treated as NOT an admin — the whole point of this check is to
    // fail closed on the side of refusing a registration, never to register one on missing information.
    //
    // Takes TenantId, not a bot token (#4527/T3) — unlike the four methods above, which run during the
    // Connect/Disconnect flow where the caller already holds a just-validated token in hand. This one
    // runs from ordinary per-update dispatch, where the Application layer only ever carries a TenantId;
    // making it resolve the token itself keeps the raw credential an Infrastructure-only concern instead
    // of asking every future caller to thread a secret through Application code that has no other reason
    // to see one.
    Task<TelegramChatMemberStatus?> GetChatMemberAsync(
        TenantId tenantId, long chatId, long telegramUserId, CancellationToken cancellationToken);
}

/// <summary>One row of the bot's command menu, as Telegram will render it.</summary>
public sealed record TelegramCommandListing(string Command, string Description);

public sealed record TelegramBotInfo(long BotId, string Username, string FirstName);

// Mirrors Telegram Bot API's ChatMember.status values (getChatMember).
public enum TelegramChatMemberStatus
{
    Creator,
    Administrator,
    Member,
    Restricted,
    Left,
    Kicked,
}
