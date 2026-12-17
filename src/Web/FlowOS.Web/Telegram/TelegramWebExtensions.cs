// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;

namespace FlowOS.Web.Telegram;

/// <summary>The host-only registrations of the Telegram area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class TelegramWebExtensions
{
    public static IServiceCollection AddTelegramWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #4823 / ADR-0005 — the platform bot. Its own pipeline, with no TenantId anywhere in it (DEC-101).
        services.Configure<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>(
            configuration.GetSection(FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions.SectionName));

        services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramBotSender, FlowOS.Web.Telegram.PlatformTelegramBotSender>();

        services.AddScoped<FlowOS.Modules.Telegram.Application.IPlatformTelegramUpdateHandler,
            FlowOS.Web.Telegram.PlatformTelegramVerificationHandler>();

        // #5136 — the sign-in door. Registration ORDER is deliberately not what separates it from the handler
        // above: each claims its own code shape and the other declines it, so this list may be reordered freely.
        // That is the point — the processor takes the first claimant and returns, and a boundary that depended
        // on this order would break invisibly, answering «посилання більше не діє» to a perfectly good code.
        services.AddScoped<FlowOS.Modules.Telegram.Application.IPlatformTelegramUpdateHandler,
            FlowOS.Web.Telegram.TelegramSignInHandler>();

        services.AddScoped<FlowOS.Web.Telegram.ITelegramSignInRegistration, FlowOS.Web.Telegram.TelegramSignInRegistration>();

        services.AddScoped<FlowOS.Web.Telegram.TelegramOidcSignIn>();

        services.AddScoped<FlowOS.Web.Telegram.ITelegramKeyAccounts, FlowOS.Web.Telegram.TelegramKeyAccounts>();

        services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient,
            FlowOS.Web.Telegram.PlatformTelegramVerificationClient>();

        services.AddScoped<FlowOS.Modules.Telegram.Application.ITelegramUpdateHandler, TelegramContactSharedHandler>();

        // #4530 — the trigger half of #4504: Scheduling's own events reach a studio's registered Telegram
        // announcement GROUPS. Registered AFTER the calendar consumers above on purpose — the drainer runs every
        // subscriber of a message inside one try, so the subscribers that keep a calendar truthful go first (see
        // StudioAnnouncementHandlerBase, which also swallows rather than poisons). ClassScheduled hangs on
        // BookingOpened, not ScheduleCreated, so a DRAFT class is never announced.
        // #4596 — the fourth key, OpenPlaceAvailable, hangs on Booking's BookingCancelled: no Scheduling event
        // says a seat was freed. Registered after WaitlistPromotionOnCancellationHandler (above) for a reason its
        // second gate depends on — by the time it runs, the freed seat has either been offered to the queue or
        // not, and it must not announce a seat that was — and after the refund consumer for the drainer's
        // one-try-per-message rule, the same as the three above.
        services.AddScoped<FlowOS.Web.Telegram.StudioAnnouncementFanOut>();

        // #2570 — the caller the Telegram module never had: connect (deep link) and disconnect (the revoke
        // handler that was registered and called by nobody).
        services.AddScoped<FlowOS.Web.Telegram.ITelegramConnectClient, FlowOS.Web.Telegram.TelegramConnectClient>();

        services.AddHealthChecks()
            .AddCheck<FlowOS.Web.Observability.PendingMigrationsHealthCheck>("migrations", tags: ["deep", "migrations"])
            .AddDbContextCheck<PlatformDbContext>("platform-db", tags: ["ready", "deep"])
            .AddDbContextCheck<IntegrationsDbContext>("integrations-db", tags: ["ready", "deep"])
            .AddDbContextCheck<SchedulingDbContext>("scheduling-db", tags: ["ready", "deep"])
            .AddDbContextCheck<BookingDbContext>("booking-db", tags: ["ready", "deep"])
            .AddDbContextCheck<CrmDbContext>("crm-db", tags: ["ready", "deep"])
            .AddDbContextCheck<AttendanceDbContext>("attendance-db", tags: ["ready", "deep"])
            .AddDbContextCheck<NotificationsDbContext>("notifications-db", tags: ["ready", "deep"])
            .AddDbContextCheck<MembershipsDbContext>("memberships-db", tags: ["ready", "deep"])
            .AddDbContextCheck<PaymentsDbContext>("payments-db", tags: ["ready", "deep"])
            .AddDbContextCheck<GamificationDbContext>("gamification-db", tags: ["ready", "deep"])
            .AddDbContextCheck<ShopDbContext>("shop-db", tags: ["ready", "deep"])
            .AddDbContextCheck<PractitionerDbContext>("practitioner-db", tags: ["ready", "deep"])
            .AddDbContextCheck<ContentHubDbContext>("content-hub-db", tags: ["ready", "deep"])
            .AddDbContextCheck<ContentHubPlatformDbContext>("content-hub-platform-db", tags: ["ready", "deep"])
            .AddDbContextCheck<TelegramDbContext>("telegram-db", tags: ["ready", "deep"])
            .AddDbContextCheck<LearningPathsDbContext>("learning-paths-db", tags: ["ready", "deep"])
            .AddDbContextCheck<RelationshipsDbContext>("relationships-db", tags: ["ready", "deep"])
            .AddDbContextCheck<LeasingDbContext>("leasing-db", tags: ["ready", "deep"])
            .AddDbContextCheck<DeveloperPlatformDbContext>("developer-platform-db", tags: ["ready", "deep"])
            .AddCheck<FlowOS.Modules.Telegram.Infrastructure.TelegramWebhookHealthCheck>("telegram-webhook", tags: ["deep"])
            .AddCheck<FlowOS.Modules.Telegram.Infrastructure.PlatformTelegramWebhookHealthCheck>(
                FlowOS.Modules.Telegram.Infrastructure.PlatformTelegramWebhookHealthCheck.CheckName, tags: ["deep"])
            .AddCheck<FlowOS.Web.Legal.LegalDocumentPublicationHealthCheck>("legal-document-publication", tags: ["deep"])
            .AddCheck<FlowOS.Web.Hiding.HidingProjectionHealthCheck>("hiding-projections", tags: ["deep"]);

        return services;
    }
}
