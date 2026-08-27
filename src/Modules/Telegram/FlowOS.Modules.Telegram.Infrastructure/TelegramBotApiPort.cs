// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;

namespace FlowOS.Modules.Telegram.Infrastructure;

internal sealed class TelegramBotApiPort : ITelegramBotApiPort
{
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

    // #4527 (T2) added the port member; the real Bot API call is T3's scope — deliberately not
    // implemented here yet, only stubbed so the solution keeps compiling against the wider interface.
    // Takes TenantId, not a bot token (see ITelegramBotApiPort) — T3's real implementation resolves the
    // tenant's bot config itself.
    public Task<TelegramChatMemberStatus?> GetChatMemberAsync(
        TenantId tenantId, long chatId, long telegramUserId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("GetChatMemberAsync is not implemented yet (#4527, Infrastructure slice T3).");
}
