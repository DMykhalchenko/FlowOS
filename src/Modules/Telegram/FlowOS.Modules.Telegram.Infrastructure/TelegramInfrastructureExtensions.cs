using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Telegram.Infrastructure;

public static class TelegramInfrastructureExtensions
{
    public static IServiceCollection AddTelegramModule(this IServiceCollection services)
    {
        services.AddScoped<TelegramUpdateDispatcher>();
        services.AddScoped<ITelegramWebhookProcessor, TelegramWebhookProcessor>();
        return services;
    }
}
