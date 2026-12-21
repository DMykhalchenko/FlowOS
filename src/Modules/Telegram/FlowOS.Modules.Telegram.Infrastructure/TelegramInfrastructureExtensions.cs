// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Handlers;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Telegram.Infrastructure;

public static class TelegramInfrastructureExtensions
{
    public static IServiceCollection AddTelegramModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Telegram")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Telegram' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<TelegramDbContext>(options => options
            .UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        services.AddScoped<ITelegramIdentityBindingRepository, TelegramIdentityBindingRepository>();
        services.AddScoped<ITelegramBotConfigurationProvider, TelegramBotConfigurationProvider>();
        services.AddScoped<TelegramUpdateDispatcher>();
        services.AddScoped<ITelegramWebhookProcessor, TelegramWebhookProcessor>();
        services.AddScoped<IPlatformTelegramWebhookProcessor, PlatformTelegramWebhookProcessor>();
        services.AddScoped<ITelegramBotIdentityProvider, TelegramBotIdentityProvider>();
        services.AddScoped<IEmptinessProbe, TelegramBindingEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TelegramIdentityBindingEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TelegramLinkCodeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TelegramAnnouncementChannelEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TelegramGroupLinkCodeEmptinessProbe>();
        services.AddScoped<ITelegramLinkCodeRepository, TelegramLinkCodeRepository>();
        services.AddScoped<IssueTelegramLinkCodeHandler>();
        services.AddScoped<ConsumeTelegramLinkCodeHandler>();
        services.AddScoped<BindTelegramIdentityHandler>();
        services.AddScoped<ITelegramBindingAdoptionCodeRepository, TelegramBindingAdoptionCodeRepository>();
        services.AddScoped<IPlatformTelegramBindingRepository, PlatformTelegramBindingRepository>();
        services.AddScoped<ITelegramPersonErasureStore, TelegramPersonErasureStore>();
        services.AddScoped<ErasePersonTelegramBindingsHandler>();
        services.AddScoped<IPlatformTelegramBindingAdminReader, PlatformTelegramBindingAdminReader>();
        // #5975, action B.
        services.AddScoped<RevokePlatformTelegramBindingByOperatorHandler>();
        // #5975, action A / DEC-137 §4 — the Telegram binding's own step of the merge.
        services.AddScoped<TransferPlatformTelegramBindingOnMergeHandler>();
        // #6029 — the studio detail's Telegram-bot section: a cross-tenant read, reachable only from PlatformAdmin/.
        services.AddScoped<FlowOS.Modules.Telegram.Application.PlatformAdmin.IPlatformAdminTelegramBotRepository,
            FlowOS.Modules.Telegram.Infrastructure.PlatformAdmin.PlatformAdminTelegramBotRepository>();
        services.AddScoped<FlowOS.Modules.Telegram.Application.PlatformAdmin.GetStudioTelegramBotForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Telegram.Application.PlatformAdmin.CountTelegramSignInCodesHandler>();
        services.AddScoped<ITelegramSignInCodeRepository, TelegramSignInCodeRepository>();
        services.AddScoped<IssueTelegramBindingAdoptionCodeHandler>();
        services.AddScoped<AdoptTelegramBindingHandler>();
        services.AddScoped<RevokeTelegramBindingHandler>();
        services.AddScoped<UpdateLastSeenHandler>();
        services.AddScoped<GetTelegramIdentityBindingHandler>();

        services.AddSingleton<ITelegramMessageTemplateResolver, TelegramMessageTemplateResolver>();
        services.AddScoped<INotificationSender, TelegramNotificationSender>();
        services.AddScoped<ITelegramUpdateHandler, TelegramBotStartCommandHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramGetScheduleHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramCreateBookingHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramCancelBookingHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramTakeSeatHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramGetUpcomingBookingsHandler>();
        services.AddScoped<ITelegramMiniAppAuthService, TelegramMiniAppAuthService>();
        services.AddScoped<ITelegramDeduplicationStore, TelegramDeduplicationStore>();
        services.AddScoped<ITelegramBotConfigRepository, TelegramBotConfigRepository>();
        services.AddScoped<ITelegramBotApiPort, TelegramBotApiPort>();
        services.AddScoped<ConnectTelegramBotHandler>();
        services.AddScoped<DisconnectTelegramBotHandler>();
        services.AddScoped<GetTelegramBotStatusHandler>();

        // #4527/#4528/#4529 — studio bot in groups.
        services.AddScoped<ITelegramAnnouncementChannelRepository, TelegramAnnouncementChannelRepository>();
        services.AddScoped<ITelegramGroupLinkCodeRepository, TelegramGroupLinkCodeRepository>();
        services.AddSingleton<ITelegramAnnouncementTemplateResolver, TelegramAnnouncementTemplateResolver>();
        services.AddScoped<ITelegramAnnouncementSender, TelegramAnnouncementSender>();
        services.AddScoped<ITelegramAnnouncementDeduplicationStore, TelegramAnnouncementDeduplicationStore>();
        services.AddScoped<ConfirmTelegramAnnouncementChannelHandler>();
        services.AddScoped<ITelegramUpdateHandler, TelegramConfirmAnnouncementCommandHandler>();
        services.AddScoped<IssueTelegramGroupLinkCodeHandler>();
        services.AddScoped<ListTelegramAnnouncementChannelsHandler>();
        services.AddScoped<RevokeTelegramAnnouncementChannelHandler>();
        services.AddHeartbeatWorker<TelegramProcessedUpdateCleanupService>(
            "telegram-processed-update-cleanup", TelegramProcessedUpdateCleanupService.CleanupInterval);
        services.AddHeartbeatWorker<PlatformTelegramWebhookMonitorWorker>(
            "platform-telegram-webhook-monitor", PlatformTelegramWebhookMonitorWorker.MonitorInterval);
        services.AddMemoryCache();

        return services;
    }
}
