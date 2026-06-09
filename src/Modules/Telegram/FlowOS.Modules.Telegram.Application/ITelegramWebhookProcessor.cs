namespace FlowOS.Modules.Telegram.Application;

public interface ITelegramWebhookProcessor
{
    Task ProcessAsync(string tenantToken, string rawJson, CancellationToken cancellationToken);
}
