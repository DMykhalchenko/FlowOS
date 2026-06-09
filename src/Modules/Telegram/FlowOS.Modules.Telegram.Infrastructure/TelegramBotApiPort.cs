using FlowOS.Modules.Telegram.Application.Ports;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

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
}
