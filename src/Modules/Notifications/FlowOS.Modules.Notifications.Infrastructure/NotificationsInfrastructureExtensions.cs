// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Notifications.Infrastructure;

public static class NotificationsInfrastructureExtensions
{
    public static IServiceCollection AddNotificationsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Notifications")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Notifications' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<NotificationsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications")));

        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IActionItemRepository, ActionItemRepository>();
        services.AddScoped<ActionItemAudience>();
        services.AddScoped<CreateActionItemHandler>();
        services.AddScoped<ResolveActionItemsHandler>();
        services.AddScoped<ExpireDueActionItemsHandler>();
        services.AddScoped<DismissActionItemHandler>();
        services.AddScoped<GetOpenActionsQueryHandler>();
        services.AddScoped<GetClosedActionsQueryHandler>();
        services.AddScoped<INotificationReadStateRepository, NotificationRepository>();
        services.AddScoped<INotificationPreferenceRepository, NotificationPreferenceRepository>();
        services.AddScoped<IPlatformNotificationPreferenceRepository, PlatformNotificationPreferenceRepository>();
        services.AddScoped<IPushSubscriptionRepository, PushSubscriptionRepository>();
        services.AddScoped<IDevicePushTokenRepository, DevicePushTokenRepository>();
        services.AddScoped<RegisterDevicePushTokenHandler>();
        services.AddScoped<RemoveDevicePushTokenHandler>();
        services.AddScoped<SendDevicePushHandler>();
        services.AddScoped<IQuietHoursRepository, QuietHoursRepository>();
        services.AddScoped<ICountdownPreferenceRepository, CountdownPreferenceRepository>();
        services.AddScoped<IWalletPassRepository, WalletPassRepository>();
        services.AddScoped<IDigestPreferenceRepository, DigestPreferenceRepository>();
        services.AddScoped<IHiddenBannerRepository, HiddenBannerRepository>();
        services.AddScoped<IDigestDeliveryQuery, DigestDeliveryQuery>();
        services.AddScoped<RequestNotificationHandler>();
        services.AddScoped<DispatchByUrgencyHandler>();
        services.AddScoped<INotificationFallbackStatusQuery>(sp => (INotificationFallbackStatusQuery)sp.GetRequiredService<INotificationRepository>());
        services.AddScoped<SubscribePushHandler>();
        services.AddScoped<MarkNotificationSentHandler>();
        services.AddScoped<MarkNotificationFailedHandler>();
        services.AddScoped<MarkNotificationUndeliverableHandler>();
        services.AddScoped<GetPendingNotificationsQueryHandler>();
        services.AddScoped<GetUnreadNotificationCountQueryHandler>();
        services.AddScoped<MarkNotificationsReadHandler>();
        services.AddScoped<SetNotificationPreferenceHandler>();
        services.AddScoped<DropNotificationPreferencesOnMergeHandler>();
        services.AddScoped<MoveNotificationRecordsOnMergeHandler>();
        services.AddScoped<INotificationErasureStore, NotificationErasureStore>();
        services.AddScoped<ErasePersonNotificationsHandler>();
        services.AddScoped<ScrubClientSubjectNotificationsHandler>();
        services.AddScoped<INotificationClientMergeStore, NotificationClientMergeStore>();
        services.AddScoped<MoveNotificationRecordsOnClientsMergedHandler>();
        services.AddScoped<PurgeExpiredNotificationsHandler>();
        services.AddScoped<SetPlatformNotificationPreferenceHandler>();
        services.AddScoped<GetNotificationPreferencesQueryHandler>();
        services.AddScoped<GetNotificationsByRecipientQueryHandler>();
        services.AddScoped<GetUnreadNotificationCountByRecipientQueryHandler>();
        services.AddScoped<MarkNotificationsReadByRecipientHandler>();
        services.AddScoped<MarkNotificationReadByRecipientHandler>();
        services.AddScoped<HideNotificationByRecipientHandler>();
        services.AddScoped<GetUnreadNotificationRefsByRecipientQueryHandler>();
        services.AddScoped<MarkNotificationsReadByIdsForRecipientHandler>();
        services.AddScoped<SetQuietHoursHandler>();
        services.AddScoped<SetCountdownPreferenceHandler>();
        services.AddScoped<GetCountdownPreferenceHandler>();
        services.AddScoped<SetQuietHoursExceptionsHandler>();
        services.AddScoped<SetDigestCadenceHandler>();
        services.AddScoped<HideBannerHandler>();
        services.AddScoped<GetHiddenBannersHandler>();
        services.AddScoped<ITenantNotificationDefaultsRepository, TenantNotificationDefaultsRepository>();
        services.AddScoped<SetTenantNotificationDefaultsHandler>();
        services.AddScoped<SetTenantDefaultQuietHoursHandler>();
        services.AddScoped<IPlatformAdminNotificationRepository, PlatformAdminNotificationRepository>();
        services.AddScoped<ListFailedNotificationsForOperatorHandler>();
        services.AddScoped<GetNotificationDeliveryOutcomesForOperatorHandler>();
        services.AddScoped<ListUndeliveredNotificationsForOperatorHandler>();
        services.AddScoped<OperatorNotificationActionHandler>();
        services.AddScoped<GetChannelWeekForOperatorHandler>();
        services.AddScoped<GetChannelActivityForOperatorHandler>();
        services.AddScoped<IEmptinessProbe, PlatformDigestPreferenceEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformHiddenBannerEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformNotificationPreferenceEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformQuietHoursEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformCountdownPreferenceEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PushSubscriptionEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, DevicePushTokenEmptinessProbe>();

        return services;
    }
}
