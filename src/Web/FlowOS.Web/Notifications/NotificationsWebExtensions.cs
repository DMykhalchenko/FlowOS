// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications;

/// <summary>The host-only registrations of the Notifications area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class NotificationsWebExtensions
{
    public static IServiceCollection AddNotificationsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #1967 — the email channel. Declared since the beginning, implemented by nobody: every notification ever
        // requested on Email was queued, retried, and delivered to no one. It is also the FIRST channel that can reach
        // a teacher or a host at all — Telegram refuses any recipient that is not a studio's CRM client (#2671).
        services.Configure<FlowOS.Modules.Notifications.Infrastructure.Email.EmailOptions>(
            configuration.GetSection(FlowOS.Modules.Notifications.Infrastructure.Email.EmailOptions.SectionName));

        // #8027 — IEmailSender is the recipient policy in front of the real SMTP sender (off unless the settings turn it on: staging, owner decision 2026-10-18);
        // one registration so a test can resolve it. Held-back letters settle in the sink and the call reports success, so nothing is retried.
        FlowOS.Modules.Notifications.Infrastructure.Email.EmailChannelServiceCollectionExtensions.AddEmailChannel(services);

        FlowOS.Modules.Notifications.Infrastructure.WebPush.WebPushChannelServiceCollectionExtensions.AddWebPushChannel(services);

        FlowOS.Modules.Notifications.Infrastructure.DevicePush.DevicePushChannelServiceCollectionExtensions.AddDevicePushChannel(services);

        services.AddScoped<FlowOS.Web.Notifications.IWebPushPayloadResolver, FlowOS.Web.Notifications.WebPushPayloadResolver>();
        services.AddSingleton<FlowOS.Modules.Notifications.Application.IDeviceSessionLiveness, FlowOS.Web.Notifications.DeviceSessionLiveness>();

        services.AddScoped<FlowOS.Web.Notifications.IEmailTemplateResolver, FlowOS.Web.Notifications.EmailTemplateResolver>();

        // #4124 — the HTML half of every letter (the EmailLetter shell, component-canon.md §14). Scoped, because it
        // reads the request/worker culture through its IStringLocalizer: a singleton would freeze one language.
        services.AddScoped<FlowOS.Web.Notifications.Letter.IEmailLetterComposer,
            FlowOS.Web.Notifications.Letter.EmailLetterComposer>();

        // #7376 / DEC-232 — opens «Відкрити» for the host and the instructor of an online class 15 minutes before its start.
        services.AddScoped<FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemSweeper>();
        services.AddScoped<FlowOS.Modules.Notifications.Application.Queries.QuietHoursWindowResolver>();
        services.AddScoped<FlowOS.Web.Notifications.ActionItems.ReplyDeadlineReminderSweeper>();

        // #5624 — reminds the teacher (2h) then teacher+host (24h) of a class that ended but was never closed,
        // then goes quiet and hands off to OccurrenceTimeoutService. BookingHostRecipientResolver/
        // RequestNotificationHandler are already registered above/below respectively.
        services.AddScoped<FlowOS.Web.Notifications.IStudioLessSenderNameResolver, FlowOS.Web.Notifications.StudioLessSenderNameResolver>();

        // #5623 — the first of three reminders in epic #5591: a person booked on an upcoming class is reminded
        // 24h and 2h before it starts. Same shape as the sweeper/service pair above.
        services.AddScoped<FlowOS.Web.Notifications.ClassWhereLine>();
        services.AddScoped<FlowOS.Web.Wallet.WalletPassContentBuilder>();
        services.AddScoped<FlowOS.Web.Wallet.WalletPassChanges>();

        services.AddScoped<FlowOS.Web.Notifications.ParticipantReminderSweeper>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.IActionItemsClient, FlowOS.Web.Notifications.ActionItems.ActionItemsClient>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.IMergeDoublePaidClient, FlowOS.Web.Notifications.ActionItems.MergeDoublePaidClient>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.IClassMoneyClient, FlowOS.Web.Notifications.ActionItems.ClassMoneyClient>();

        // #2907 — one human-label resolver shared by the inbox and the «Сповіщення» feed cell (§8: no raw key to UI).
        services.AddScoped<FlowOS.Web.Notifications.INotificationLabelResolver, FlowOS.Web.Notifications.NotificationLabelResolver>();
        services.AddScoped<FlowOS.Web.Notifications.IMyEventRows, FlowOS.Web.Notifications.MyEventRows>();
        services.AddScoped<FlowOS.Web.Notifications.IMyEventsClient, FlowOS.Web.Notifications.MyEventsClient>();
        services.AddScoped<FlowOS.Web.Notifications.ActionItems.INeedsActionRows, FlowOS.Web.Notifications.ActionItems.NeedsActionRows>();
        services.AddScoped<FlowOS.Web.Notifications.IMyActionsClient, FlowOS.Web.Notifications.ActionItems.MyActionsClient>();

        // #2876 — first-run "next step" nudge seeder, invoked from MainLayout after the active facet resolves.
        services.AddScoped<FlowOS.Web.Notifications.FirstRunNudgeService>();
        services.AddScoped<FlowOS.Web.Shell.IFirstRunNudges>(sp => sp.GetRequiredService<FlowOS.Web.Notifications.FirstRunNudgeService>());

        // #8950 / INV-SCH-020 — «Додайте адресу заняття» for an in-person class with no studio and no place: opened by the clock behind Release.Scheduling.ClassPlaceItem,
        // closed by the place being set or the class being cancelled.
        services.AddScoped<FlowOS.Web.Notifications.ActionItems.ClassPlaceItemSweeper>();

        // #7921 / DEC-362 — «Walk-in без відмітки»: a walk-in booking left without a mark ten minutes after it was made, asked of the host by the clock. Dark behind Release.Attendance.WalkInUnmarkedItem.
        services.AddScoped<FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemSweeper>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassSweeper>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemSweeper>();

        services.AddScoped<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingResolver>();

        // #9400 — the other subscriber of MessageSent: a web push to the person written to (or to a space's owner and administrators).
        services.AddScoped<FlowOS.Web.Notifications.IMessagePushContent, FlowOS.Web.Notifications.MessagePushContent>();

        services.AddScoped<FlowOS.Web.Notifications.FamilyAddressee>();
        services.AddScoped<FlowOS.Web.Notifications.ClassMoveBookedNotifier>();

        services.AddScoped<FlowOS.Web.PlatformServices.IPushAskDeviceState, FlowOS.Web.Notifications.JsPushAskDeviceState>();
        services.AddScoped<FlowOS.Web.Notifications.PushAskPrompt>();

        return services;
    }
}
