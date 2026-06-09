namespace FlowOS.Modules.Telegram.Application.Ports;

public interface ITelegramBotApiPort
{
    Task<TelegramBotInfo?> ValidateBotTokenAsync(string botToken, CancellationToken cancellationToken);
    Task RegisterWebhookAsync(string botToken, string webhookUrl, string webhookSecret, CancellationToken cancellationToken);
    Task DeregisterWebhookAsync(string botToken, CancellationToken cancellationToken);
}

public sealed record TelegramBotInfo(long BotId, string Username, string FirstName);
