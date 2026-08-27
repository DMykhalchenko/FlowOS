// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramBotApiPort : ITelegramBotApiPort
{
    private readonly TelegramDbContext _db;
    private readonly ILogger<TelegramBotApiPort> _logger;

    public TelegramBotApiPort(TelegramDbContext db, ILogger<TelegramBotApiPort> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<TelegramBotInfo?> ValidateBotTokenAsync(string botToken, CancellationToken cancellationToken)
    {
        try
        {
            var client = new TelegramBotClient(botToken);
            var me = await client.GetMe(cancellationToken);
            return new TelegramBotInfo(me.Id, me.Username ?? string.Empty, me.FirstName);
        }
        catch
        {
            return null;
        }
    }

    public async Task RegisterWebhookAsync(
        string botToken,
        string webhookUrl,
        string webhookSecret,
        CancellationToken cancellationToken)
    {
        var client = new TelegramBotClient(botToken);
        await client.SetWebhook(
            webhookUrl,
            secretToken: webhookSecret,
            allowedUpdates: [UpdateType.Message, UpdateType.CallbackQuery, UpdateType.MyChatMember],
            cancellationToken: cancellationToken);
    }

    public async Task DeregisterWebhookAsync(string botToken, CancellationToken cancellationToken)
    {
        var client = new TelegramBotClient(botToken);
        await client.DeleteWebhook(cancellationToken: cancellationToken);
    }

    public async Task PublishBotPresentationAsync(
        string botToken,
        IReadOnlyList<TelegramCommandListing> commands,
        string description,
        string? miniAppUrl,
        CancellationToken cancellationToken)
    {
        var client = new TelegramBotClient(botToken);

        await client.SetMyCommands(
            commands.Select(c => new BotCommand { Command = c.Command, Description = c.Description }),
            cancellationToken: cancellationToken);

        // Both descriptions: the long one shows on the bot's profile, the short one under its name
        // in chat lists and search. Setting only the long one leaves the place people actually
        // browse still blank.
        await client.SetMyDescription(description, cancellationToken: cancellationToken);
        await client.SetMyShortDescription(description, cancellationToken: cancellationToken);

        // With a Mini App the menu button launches it; without one, fall back to the command list
        // rather than leaving whatever a previous connection set. Reconnecting a bot that used to
        // have a Mini App must not strand a dead button in the client.
        if (!string.IsNullOrWhiteSpace(miniAppUrl))
        {
            await client.SetChatMenuButton(
                menuButton: new MenuButtonWebApp
                {
                    Text = "FlowOS",
                    WebApp = new WebAppInfo { Url = miniAppUrl }
                },
                cancellationToken: cancellationToken);
        }
        else
        {
            await client.SetChatMenuButton(
                menuButton: new MenuButtonCommands(),
                cancellationToken: cancellationToken);
        }
    }

    // #4527/#4528 — the live check a /confirm handler needs. Fails closed (null) on every path that
    // does not positively resolve a status: no enabled bot config for the tenant, the bot has never seen
    // this chat, or the Bot API call itself fails — a /confirm attempt must never be treated as
    // admin-verified on missing information.
    public async Task<TelegramChatMemberStatus?> GetChatMemberAsync(
        TenantId tenantId, long chatId, long telegramUserId, CancellationToken cancellationToken)
    {
        var config = await _db.TelegramBotConfigs
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.IsEnabled, cancellationToken)
            .ConfigureAwait(false);

        if (config is null)
        {
            _logger.LogWarning("No active bot config for tenant {TenantId}; cannot check chat membership", tenantId);
            return null;
        }

        try
        {
            var client = new TelegramBotClient(config.BotToken);
            var member = await client.GetChatMember(chatId, telegramUserId, cancellationToken).ConfigureAwait(false);
            return Map(member.Status);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex,
                "GetChatMember failed for chat {ChatId}, user {UserId}, tenant {TenantId}",
                chatId, telegramUserId, tenantId);
            return null;
        }
    }

    private static TelegramChatMemberStatus Map(ChatMemberStatus status) => status switch
    {
        ChatMemberStatus.Creator => TelegramChatMemberStatus.Creator,
        ChatMemberStatus.Administrator => TelegramChatMemberStatus.Administrator,
        ChatMemberStatus.Member => TelegramChatMemberStatus.Member,
        ChatMemberStatus.Restricted => TelegramChatMemberStatus.Restricted,
        ChatMemberStatus.Left => TelegramChatMemberStatus.Left,
        ChatMemberStatus.Kicked => TelegramChatMemberStatus.Kicked,
        _ => throw new InvalidOperationException($"telegram.unknown_chat_member_status.{status}"),
    };
}
