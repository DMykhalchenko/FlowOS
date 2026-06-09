namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramBotConfigurationProvider
{
    Task<TelegramBotConfiguration?> GetByWebhookTokenAsync(string webhookToken, CancellationToken cancellationToken);
}
