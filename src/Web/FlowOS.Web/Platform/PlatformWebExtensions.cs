// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary>The host-only registrations of the Platform area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class PlatformWebExtensions
{
    public static IServiceCollection AddPlatformWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.AccountLockHidingBackfill>();

        services.AddScoped<FlowOS.Web.Platform.IPublicStudioDirectoryClient, FlowOS.Web.Platform.PublicStudioDirectoryClient>();

        services.AddScoped<FlowOS.Web.Platform.INearbyStudioDirectoryClient, FlowOS.Web.Platform.NearbyStudioDirectoryClient>();

        services.AddScoped<FlowOS.Web.Platform.IEmptinessCalculator, FlowOS.Web.Platform.EmptinessCalculator>();

        services.AddScoped<FlowOS.Web.Platform.IUsersAdminClient, FlowOS.Web.Platform.UsersAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IStudiosAdminClient, FlowOS.Web.Platform.StudiosAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformAppsAdminClient, FlowOS.Web.Platform.PlatformAppsAdminClient>();

        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IStudioOwnerNameReader, FlowOS.Web.Platform.StudioOwnerNameReader>();

        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IOperatorSupportMessenger, FlowOS.Web.Platform.OperatorSupportMessenger>();

        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IOperatorSupportThreads, FlowOS.Web.Platform.OperatorSupportThreads>();

        services.AddScoped<FlowOS.Web.Platform.IPractitionersAdminClient, FlowOS.Web.Platform.PractitionersAdminClient>();

        // #5988 — cross-tenant notification failures and SMS issuance for /platform/notifications.
        services.AddScoped<FlowOS.Web.Platform.IPlatformNotificationsAdminClient, FlowOS.Web.Platform.NotificationsOperabilityAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformNotificationDeliveryClient, FlowOS.Web.Platform.PlatformNotificationDeliveryClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformWeekClient, FlowOS.Web.Platform.PlatformWeekClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformAttentionClient, FlowOS.Web.Platform.PlatformAttentionClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformIntegrationsAdminClient, FlowOS.Web.Platform.IntegrationsOperabilityAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformProvidersClient, FlowOS.Web.Platform.PlatformProvidersClient>();

        services.Configure<FlowOS.Web.Platform.PlatformIntegrationsOptions>(configuration.GetSection(FlowOS.Web.Platform.PlatformIntegrationsOptions.SectionName));

        // DEC-321 (#7585 layer 4) — the platform bot's «Перевірити зʼєднання»; the monobank and SMS probes are the Platform module's own.
        services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.IProviderConnectionProbe, FlowOS.Web.Platform.TelegramConnectionProbe>();

        // #5976 / DEC-141 — the operator account controls. The notifier lives in Web because it owns the channels
        // (SMTP, the platform Telegram bot); the handler that needs it is registered beside it so a host that never
        // wires one cannot resolve the handler at all.
        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.IAccountLockNotifier, FlowOS.Web.Platform.AccountLockNotifier>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.ITelegramKeyBinding, FlowOS.Web.Platform.TelegramKeyBinding>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.AccountControlHandler>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Identity.ReviewAccountHandler>();

        // #5975, action A / DEC-137 — the account merge.
        services.AddScoped<FlowOS.Modules.Platform.Application.Merges.MergeAccountsHandler>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Merges.ReleaseEmptyDuplicateHandler>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Hiding.CatalogueHideHandler>();

        services.AddSingleton<FlowOS.Web.Platform.SupportContactResolver>();

        services.AddScoped<FlowOS.Web.Platform.AccountLockMessageComposer>();

        // #5976 — the choke point every sign-in door funnels through; registered AFTER Identity's own so it wins.
        services.AddScoped<Microsoft.AspNetCore.Identity.SignInManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>, FlowOS.Web.Account.FlowOSSignInManager>();

        services.AddScoped<FlowOS.Web.Platform.IOperatorAuditAdminClient, FlowOS.Web.Platform.OperatorAuditAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IMetricsAdminClient, FlowOS.Web.Platform.MetricsAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IPlatformRolesAdminClient, FlowOS.Web.Platform.PlatformRolesAdminClient>();

        // #4076 — the PlatformAdmin operator queue for conversion leads, same split shape as the privacy pair
        // above: no self-service client exists on the other side because a lead has no account to view it from.
        services.AddScoped<FlowOS.Web.Platform.IConversionLeadAdminClient, FlowOS.Web.Platform.ConversionLeadAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.IFeedbackAdminClient, FlowOS.Web.Platform.FeedbackAdminClient>();

        services.AddScoped<FlowOS.Web.Platform.ISupportInboxAdminClient, FlowOS.Web.Platform.SupportInboxAdminClient>();

        // #5972 — the platform home's per-queue counts; read-only, each count in its own child scope.
        services.AddScoped<FlowOS.Web.Platform.IPlatformWorkQueueClient, FlowOS.Web.Platform.PlatformWorkQueueClient>();

        // #5987 — the stuck-outbox-events page's data door: Support+ list read, Admin-only requeue (DEC-138).
        services.AddScoped<FlowOS.Web.Platform.IPlatformOutboxAdminClient, FlowOS.Web.Platform.PlatformOutboxAdminClient>();

        // #5617 — FlowOS's own social accounts, linked from the public footer. Bound unconditionally; an unset
        // or malformed URL is dropped by the options type itself, so the footer simply carries fewer links
        // rather than needing a registration that differs per stand.
        services.Configure<FlowOS.Web.Platform.PublicSocialLinksOptions>(
            configuration.GetSection(FlowOS.Web.Platform.PublicSocialLinksOptions.SectionName));
        services.AddSingleton<FlowOS.Web.Presentation.IPublicChromeSettings, FlowOS.Web.Platform.PublicChromeSettingsProvider>();

        // #6976 slice 2 — ReleaseNotePublished (slice 1's publication event) had no consumer: a published window was
        // readable on the What's New page but nobody was told. This handler fans it out role-scoped and in-app,
        // behind the default-off Release.Delivery.ReleaseNotifications flag. The recipient resolver is the one Web
        // class that reads Identity for the roster (IdentityPlatformAdminResolver's sibling).
        services.AddScoped<FlowOS.Web.Platform.IReleaseAudienceRecipientResolver, FlowOS.Web.Platform.IdentityReleaseAudienceRecipientResolver>();

        // #6977 — the SUBMITTER-facing side: an opted-in submitter (FeedbackSubmission.SubmittedBy, DEC-160) is told
        // in-app as their feedback is addressed. The received handler shares FeedbackSubmissionCaptured with the
        // admin handler directly above — the drainer dispatches a committed event to every subscriber for its type.
        services.AddScoped<FlowOS.Web.Platform.FeedbackSubmitterNotifier>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackReplyDelivery, FlowOS.Web.Platform.FeedbackReplySender>();

        services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackSpaceHandOver, FlowOS.Web.Platform.FeedbackSpaceHandOver>();

        // #3883 — a GDPR request notified nobody at either end: all four privacy events reached the outbox and
        // the drainer marked each handled-with-no-subscriber. The arrival pair alerts whoever currently holds a
        // platform admin role (the queue's own audience); the terminal pair tells the person who asked.
        services.AddScoped<FlowOS.Web.Platform.IPlatformAdminResolver, FlowOS.Web.Platform.IdentityPlatformAdminResolver>();

        // #3915 — the shared admin fan-out (arrival and reminder), the address read while the account still
        // exists, and the sweep that finds a request nobody was told about: one alerted into an empty room, one
        // alerted and forgotten, or one created before the consumers above existed.
        services.AddScoped<FlowOS.Web.Platform.IActorAddressResolver, FlowOS.Web.Platform.IdentityActorAddressResolver>();

        // #3922 — the fan-out itself is shared by every platform-scoped alert (privacy request, conversion lead).
        services.AddScoped<FlowOS.Web.Platform.PlatformAdminAlerter>();

        services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsAutofillDomain, FlowOS.Web.Presentation.SignInSmsAutofillDomain>();

        return services;
    }
}
