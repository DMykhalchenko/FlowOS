// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Privacy;
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Web.Privacy;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.FileProviders;
using FlowOS.Web;
using FlowOS.Media;
using FlowOS.Web.Media;
using FlowOS.Web.Observability;
using FlowOS.Web.GDPR;
using FlowOS.Web.Security;
using Serilog;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Infrastructure;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Infrastructure;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Infrastructure;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.CRM.Infrastructure;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Memberships.Infrastructure;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using FlowOS.Modules.Payments.Infrastructure;
using FlowOS.Modules.Payments.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Signing;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Infrastructure;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using FlowOS.Modules.Scheduling.Infrastructure;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Adapters;
using FlowOS.Web.Admin;
using FlowOS.Web.Badges;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Geo;
using FlowOS.Web.Public;
using FlowOS.Web.CRM;
using FlowOS.Web.Entitlements;
using FlowOS.Web.Memberships;
using FlowOS.Web.Gamification;
using FlowOS.Modules.Shop.Infrastructure;
using FlowOS.Modules.Shop.Infrastructure.Persistence;
using FlowOS.Web.Middleware;
using FlowOS.Web.Shop;
using FlowOS.Web.Payments;
using FlowOS.Web.Platform;
using FlowOS.Web.Notifications;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Modules.Relationships.Infrastructure;
using FlowOS.Modules.Compliance.Infrastructure;
using FlowOS.Modules.DeveloperPlatform.Infrastructure;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Compliance.Infrastructure.Persistence;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using FlowOS.Modules.ContentHub.Infrastructure;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.LearningPaths.Infrastructure;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Web.Telegram;
using FlowOS.Web.Feeds;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Leasing.Infrastructure;
using FlowOS.Modules.Leasing.Infrastructure.Persistence;
using FlowOS.Web.Messenger;
using FlowOS.Web.Integrations;
using FlowOS.Web.Account;
using FlowOS.Web.SEO;
using FlowOS.Web.SEO.SocialCards;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Radzen;

var builder = WebApplication.CreateBuilder(args);

// #5394 — prod's log stream went silent for two days with no trace of why: Serilog swallows any
// exception a sink's Emit throws (so one broken sink can't crash the app or block the others) and
// reports it only through SelfLog, which nothing in this repo ever enabled. Writing straight to
// stderr rather than through a logger avoids the obvious circularity of diagnosing a dead log
// pipeline through the log pipeline itself.
Serilog.Debugging.SelfLog.Enable(
    ObservabilityExtensions.BuildSelfLogWriter(msg => Console.Error.WriteLine($"[Serilog SelfLog] {msg}")));

builder.Host.UseSerilog((ctx, cfg) =>
{
    cfg.ReadFrom.Configuration(ctx.Configuration)
       .Enrich.FromLogContext()
       .Enrich.WithProperty("Application", "FlowOS.Web")
       .Enrich.With<QueryStringRedactionEnricher>()
       .Enrich.With<SecretPathRedactionEnricher>()
       .WriteTo.Console(new Serilog.Formatting.Compact.CompactJsonFormatter());

    // Export logs via OTLP when an endpoint is configured (Aspire dashboard, etc.). The console
    // sink stays; LogContext already carries CorrelationId + TenantId, so they ride along as OTLP
    // log attributes. No-op when the endpoint is unset.
    ObservabilityExtensions.ConfigureSerilogOtlpSink(cfg, ctx.Configuration);
});

builder.Services.AddPlatformInfrastructure(builder.Configuration);
// #10061 — on a stand with VerificationStand enabled, a synthetic +999 number is not sent to the SMS provider
// (it would refuse it) but kept for the verification pass to read. Never in Production; MapVerificationStandEndpoints
// aborts the boot for the same combination, this just keeps the decoration from being wired there at all.
if (builder.Configuration.GetValue<bool>($"{FlowOS.Web.Account.VerificationStandOptions.SectionName}:Enabled")
    && !builder.Environment.IsProduction())
{
    var smsSender = builder.Services.Last(d => d.ServiceType == typeof(FlowOS.Modules.Platform.Application.Identity.ISmsSender));
    var innerFactory = smsSender.ImplementationFactory
        ?? throw new InvalidOperationException("verification_stand.sms_sender_not_factory_registered");
    builder.Services.Remove(smsSender);
    builder.Services.AddSingleton<FlowOS.Web.Account.SyntheticSmsOutbox>();
    builder.Services.Add(ServiceDescriptor.Describe(
        typeof(FlowOS.Modules.Platform.Application.Identity.ISmsSender),
        sp => new FlowOS.Web.Account.SyntheticPhoneSmsSender(
            (FlowOS.Modules.Platform.Application.Identity.ISmsSender)innerFactory(sp),
            sp.GetRequiredService<FlowOS.Web.Account.SyntheticSmsOutbox>()),
        smsSender.Lifetime));
    builder.Services.Replace(ServiceDescriptor.Singleton<
        FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability,
        FlowOS.Web.Account.StandSmsChannelAvailability>());
}
// #5421 — AddPlatformInfrastructure registers the social providers; this decides what the person sees
// when one of them refuses the token exchange. Without it the refusal is an unhandled exception.
builder.Services.AddSocialAuthRemoteFailureHandling();
builder.Services.AddIntegrationsInfrastructure(builder.Configuration);
builder.Services.AddSchedulingInfrastructure(builder.Configuration);
builder.Services.AddBookingInfrastructure(builder.Configuration);
builder.Services.AddCrmInfrastructure(builder.Configuration);
builder.Services.AddAttendanceInfrastructure(builder.Configuration);
builder.Services.AddNotificationsInfrastructure(builder.Configuration);
builder.Services.AddMembershipsInfrastructure(builder.Configuration);
// #3991 — the subject kinds whose abandonment somebody is listening for, and the reason the list lives
// HERE: this file is where the listeners are registered (MembershipPurchaseOnOrderUnattemptedHandler and,
// since #5566, ReleaseSeatOnOrderUnattemptedHandler — both below), so the two facts sit in one place. Payments takes them as opaque strings and never interprets
// them (ADR-0004). Adding an OrderAbandonedWithoutAttempt subscriber for a new kind of subject means
// adding its prefix here too — without it the sweep will never announce that kind at all.
builder.Services.AddPaymentsInfrastructure(
    builder.Configuration,
    [FlowOS.Web.Payments.MembershipPurchaseOrderId.Prefix, FlowOS.Web.Payments.BookingPaymentOrderId.Prefix]);
builder.Services.AddShopInfrastructure(builder.Configuration);
builder.Services.AddGamificationInfrastructure(builder.Configuration);
builder.Services.AddPractitionerInfrastructure(builder.Configuration);
builder.Services.AddRelationshipsInfrastructure(builder.Configuration);
// #3128/#6142 — the contact-disclosure audit control (docs/architecture/privacy-and-compliance.md →
// Deferred Controls), shipped once a second contact surface (PaymentDetail) required it.
builder.Services.AddComplianceInfrastructure(builder.Configuration);
builder.Services.AddDeveloperPlatformInfrastructure(builder.Configuration);
builder.Services.AddSingleton<ConsentClient>();
builder.Services.AddSingleton<IDeveloperConsoleClient, DeveloperConsoleClient>();
builder.Services.AddSingleton<FlowOS.Web.DeveloperPlatform.IStudioAppsClient, FlowOS.Web.DeveloperPlatform.StudioAppsClient>();
builder.Services.AddOptions<PublicApiRateLimitOptions>().BindConfiguration(PublicApiRateLimitOptions.SectionName);
builder.Services.AddSingleton<PublicApiLimits>();
builder.Services.AddWebhookEventHandlers();
builder.Services.AddTelegramModule(builder.Configuration);
builder.Services.AddMessengerModule(builder.Configuration);
builder.Services.AddLeasingModule(builder.Configuration);
builder.Services.AddConversationsModule(builder.Configuration);
builder.Services.AddScoped<ITelegramSchedulePort, TelegramScheduleAdapter>();
builder.Services.AddScoped<ITelegramBookingPort, TelegramBookingAdapter>();
builder.Services.AddScoped<IJwtTokenService, TelegramJwtService>();
builder.Services.AddScoped<IssueTelegramMiniAppTokenHandler>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.CancelClassWithOutcomesService>();
// #4513 — reads CRM's Client (phone + LinkedActorId), so it lives here rather than inside the Telegram
// module's own DI wiring (Telegram must not reference CRM directly, AGENTS.md) even though the interface
// it implements — ITelegramUpdateHandler — is the same one the module's own handlers register below.
builder.Services.AddScoped<FlowOS.Web.Account.IActorPhoneVerification, FlowOS.Web.Account.ActorPhoneVerification>();

// #4823 / ADR-0005 — the platform bot. Its own pipeline, with no TenantId anywhere in it (DEC-101).
builder.Services.Configure<FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions>(
    builder.Configuration.GetSection(FlowOS.Modules.Telegram.Application.PlatformTelegramBotOptions.SectionName));
builder.Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramBotSender, FlowOS.Web.Telegram.PlatformTelegramBotSender>();
builder.Services.AddScoped<FlowOS.Modules.Telegram.Application.IPlatformTelegramUpdateHandler,
    FlowOS.Web.Telegram.PlatformTelegramVerificationHandler>();

// #5136 — the sign-in door. Registration ORDER is deliberately not what separates it from the handler
// above: each claims its own code shape and the other declines it, so this list may be reordered freely.
// That is the point — the processor takes the first claimant and returns, and a boundary that depended
// on this order would break invisibly, answering «посилання більше не діє» to a perfectly good code.
builder.Services.AddScoped<FlowOS.Modules.Telegram.Application.IPlatformTelegramUpdateHandler,
    FlowOS.Web.Telegram.TelegramSignInHandler>();
builder.Services.AddScoped<FlowOS.Web.Telegram.ITelegramSignInRegistration, FlowOS.Web.Telegram.TelegramSignInRegistration>();
builder.Services.AddScoped<FlowOS.Web.Telegram.TelegramOidcSignIn>();
builder.Services.AddScoped<FlowOS.Web.Telegram.ITelegramKeyAccounts, FlowOS.Web.Telegram.TelegramKeyAccounts>();
builder.Services.AddScoped<FlowOS.Web.Telegram.IPlatformTelegramVerificationClient,
    FlowOS.Web.Telegram.PlatformTelegramVerificationClient>();
builder.Services.AddScoped<FlowOS.Modules.Telegram.Application.ITelegramUpdateHandler, TelegramContactSharedHandler>();
builder.Services.AddHeartbeatWorker<TelegramNotificationDispatchWorker>(
    "notifications-telegram-dispatch", TelegramNotificationDispatchWorker.PollInterval);
// #3710 — the Messenger channel's dispatcher. Registered here rather than in the module, like Telegram's:
// composing Notifications with Messenger is a Web-layer job, since module Application projects never
// reference each other directly.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.MessengerNotificationDispatchWorker>(
    "notifications-messenger-dispatch", FlowOS.Web.Notifications.MessengerNotificationDispatchWorker.PollInterval);

// #1967 — the email channel. Declared since the beginning, implemented by nobody: every notification ever
// requested on Email was queued, retried, and delivered to no one. It is also the FIRST channel that can reach
// a teacher or a host at all — Telegram refuses any recipient that is not a studio's CRM client (#2671).
builder.Services.Configure<FlowOS.Modules.Notifications.Infrastructure.Email.EmailOptions>(
    builder.Configuration.GetSection(FlowOS.Modules.Notifications.Infrastructure.Email.EmailOptions.SectionName));
// #8027 — IEmailSender is the recipient policy in front of the real SMTP sender (off unless the settings turn it on: staging, owner decision 2026-10-18);
// one registration so a test can resolve it. Held-back letters settle in the sink and the call reports success, so nothing is retried.
FlowOS.Modules.Notifications.Infrastructure.Email.EmailChannelServiceCollectionExtensions.AddEmailChannel(builder.Services);
FlowOS.Modules.Notifications.Infrastructure.WebPush.WebPushChannelServiceCollectionExtensions.AddWebPushChannel(builder.Services);
builder.Services.AddScoped<FlowOS.Web.Notifications.IWebPushPayloadResolver, FlowOS.Web.Notifications.WebPushPayloadResolver>();
builder.Services.AddScoped<FlowOS.Web.Notifications.IEmailTemplateResolver, FlowOS.Web.Notifications.EmailTemplateResolver>();
// #4124 — the HTML half of every letter (the EmailLetter shell, component-canon.md §14). Scoped, because it
// reads the request/worker culture through its IStringLocalizer: a singleton would freeze one language.
builder.Services.AddScoped<FlowOS.Web.Notifications.Letter.IEmailLetterComposer,
    FlowOS.Web.Notifications.Letter.EmailLetterComposer>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.EmailNotificationDispatchWorker>(
    "notifications-email-dispatch", FlowOS.Web.Notifications.EmailNotificationDispatchWorker.CycleInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.WebPushNotificationDispatchWorker>(
    "notifications-webpush-dispatch", FlowOS.Web.Notifications.WebPushNotificationDispatchWorker.CycleInterval);
// #2862 — batches digest-flagged notifications into one email per recipient (the per-item workers skip them).
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.DigestDispatchWorker>(
    "notifications-digest-dispatch", FlowOS.Web.Notifications.DigestDispatchWorker.CycleInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.DemandDigestLineWorker>(
    "notifications-demand-digest-line", FlowOS.Web.Notifications.DemandDigestLineWorker.CycleInterval);
// #2602 — the clock behind the waitlist: a promotion that lapses must free its seat for the next person,
// and nobody opening a page is what makes that happen.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Booking.WaitlistPromotionExpiryWorker>(
    "booking-waitlist-promotion-expiry", FlowOS.Web.Booking.WaitlistPromotionExpiryWorker.SweepInterval);
// #7349 — «Потребує дії»: an item whose deadline passed closes as Expired.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.ActionItemExpiryWorker>(
    "notifications-action-item-expiry", FlowOS.Web.Notifications.ActionItems.ActionItemExpiryWorker.SweepInterval);
// #7422 / DEC-255 D21-K11 — a hosting request left Pending past the class start is moved to Expired.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.SlotHostingRequestExpirySweeper>(
    "scheduling-slot-hosting-request-expiry", FlowOS.Web.Notifications.ActionItems.SlotHostingRequestExpirySweeper.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.SubstitutionRequestExpirySweeper>(
    "scheduling-substitution-request-expiry", FlowOS.Web.Notifications.ActionItems.SubstitutionRequestExpirySweeper.SweepInterval);
// #7376 / DEC-232 — opens «Відкрити» for the host and the instructor of an online class 15 minutes before its start.
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemService>(
    "notifications-join-online-host-item", FlowOS.Web.Notifications.ActionItems.JoinOnlineHostItemService.SweepInterval);
// #5394 — an unconditional proof-of-life line for the log pipeline itself, so its absence in
// Loki/podman logs is the signal rather than something inferred from the silence of business workers.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Observability.LoggingHeartbeatWorker>(
    "logging-heartbeat", FlowOS.Web.Observability.LoggingHeartbeatWorker.HeartbeatInterval);
builder.Services.AddContentHubInfrastructure(builder.Configuration);
builder.Services.AddLearningPathsInfrastructure(builder.Configuration);
builder.Services.AddMediaCapability(builder.Configuration);
// #7545 (D52-X20) — the link cards: drawn on the first request, named by the hash of what they show, kept in the media store. The sources of the three page types are registered with their pages (ISocialCardSource).
builder.Services.AddSingleton<FlowOS.Web.SEO.SocialCards.SocialCardService>();
builder.Services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.SpaceSocialCardSource>();
builder.Services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.InstructorSocialCardSource>();
builder.Services.AddSingleton<FlowOS.Web.SEO.SocialCards.ISocialCardSource, FlowOS.Web.SEO.SocialCards.EventSocialCardSource>();
// FlowOS#11048 layer 2 — the reset of a stand state to a new generation; reachable only through the signed stand-state door, which exists only where the verification stand is enabled.
builder.Services.AddScoped<FlowOS.Web.Seeding.StandStateReset>();
// FlowOS#11048 layer 3 — the weekly purge of archived generations. Registered everywhere so the heartbeat guard sees it; the worker does nothing unless the verification stand is on, and the purge itself refuses Production.
builder.Services.AddScoped<FlowOS.Web.Seeding.StandGenerationPurge>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Seeding.StandGenerationPurgeService>("stand-generation-purge", FlowOS.Web.Seeding.StandGenerationPurgeService.CheckInterval);
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.ContentHubShowcaseScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherActivationScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherPreHostScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostActivationScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentFirstContactScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentFirstBookingScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentReturningScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherRegularCycleScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostFillingScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudiosWithScheduleScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoMembershipConsumptionScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentMembershipEndingScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentDebtScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentPaymentsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudentGoogleNoPhoneScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostFullRoomScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostDebtsAndRefundsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostGatesAndAcquirersScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostProdLikeScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTrialClassScenario>();
// #4871 — the «Синтез» reference studio's PII (host name, address, telephone, biography, price list)
// moved out of tracked source into config. No ValidateOnStart, unlike Pricing above: this section is read
// only by the opt-in `reference-syntez` seed scenario and by SyntezProductionProvisioner behind its own
// env-var gate, so an ordinary deployment that runs neither must not fail to boot over it. Each read site
// throws its own loud, specific error (ReferenceTenantOptions.Required) if invoked unconfigured.
builder.Services.AddOptions<FlowOS.Web.Studios.ReferenceTenantOptions>()
    .Bind(builder.Configuration.GetSection(FlowOS.Web.Studios.ReferenceTenantOptions.SectionName));
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.ReferenceSyntezScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoBookableStandScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSyntezAdScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoCollaborationScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandMembershipsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandExtrasScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandClassesScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandStatesScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.VerificationStandRelationsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHotelingScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoLearningPlansScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSoloTeacherScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoTeacherStudentsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoStudioClientsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHelpArticlesScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoHostShopScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.DemoSyntheticPhonesScenario>();
// #7289 — the dataset the v3.1 mockup wave is drawn on; selected only by FLOWOS_SEED_PROFILE=mockups.
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsOperatorScenario>();
builder.Services.AddScoped<FlowOS.Web.Seeding.ISeedScenario, FlowOS.Web.Seeding.MockupsClassPartsScenario>();
// #3058 — the single answer to "what does 19:00 mean". Singleton because it is one configured zone,
// not per-request state; see StudioTime for why it is not a per-tenant lookup.
builder.Services.AddSingleton<FlowOS.Web.Scheduling.StudioTime>();
builder.Services.AddSingleton<FlowOS.Modules.Scheduling.Application.Commands.IScheduleTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());
// #7335 / DEC-403 — the weeks of a streak are Monday to Sunday on the same studio clock.
builder.Services.AddSingleton<FlowOS.Modules.Gamification.Application.Rewards.IStreakTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());
// D52-X66 / DEC-433 (#12216) — the months of the online-payment limit, in the same studio zone as the weeks of the online-class quota.
builder.Services.AddSingleton<FlowOS.Modules.Payments.Application.Quotas.IPaymentsTimeZone>(sp => sp.GetRequiredService<FlowOS.Web.Scheduling.StudioTime>());

// #3537 — address suggestions are fetched by US now, not by the browser, so the geocoder call needs a
// server-side HttpClient. A named/typed client rather than `new HttpClient()`: connection reuse matters
// for an endpoint hit several times per typed address, and a hard timeout matters more — a geocoder that
// hangs must not hold a request thread while a studio owner waits for a menu that is only an accelerator.
builder.Services.AddSingleton<GeoSuggestionCache>();
// #4016 — FlowAvatar's procedural nebula, cached process-wide. Singleton, not scoped: the render is a pure
// function of the parameters in its key and the key carries no display name, so there is nothing per-circuit
// about it and a per-circuit cache would miss on every first render of every visitor.
builder.Services.AddSingleton<FlowOS.Web.Components.Shared.Nebula.FlowAvatarNebulaCache>();
builder.Services.AddHttpClient<PhotonGeoSuggestionProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
    // komoot's public instance asks callers to identify themselves; an anonymous flood is what gets a
    // fair-use consumer blocked. This names US, never the end user — that is the whole point of #3537.
    client.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS/1.0 (+https://github.com/DMykhalchenko/FlowOS)");
});
// #6506 — the map-picker's tile source (OsmTileProvider). Same UA-identification rule as Photon above:
// OSM's tile usage policy asks callers to identify themselves rather than look like an anonymous browser
// flood, and a short timeout keeps a hung tile host from holding a request thread for a picker that is
// an accelerator, not a gate.
builder.Services.AddHttpClient<FlowOS.Web.Geo.OsmTileProvider>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS/1.0 (+https://github.com/DMykhalchenko/FlowOS)");
});
// #4518 — probes the Maps Embed API server-side so a refused key degrades to "no map" instead of
// Google's own error box reaching a public visitor. Singleton: the verdict is cached in-process, keyed
// by nothing (one platform-wide key), so a scoped/transient client would just re-probe every request.
builder.Services.AddHttpClient(FlowOS.Web.Maps.GoogleMapsEmbedKeyProbe.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe, FlowOS.Web.Maps.GoogleMapsEmbedKeyProbe>();
builder.Services.AddScoped<FlowOS.Web.Seeding.SeedRunner>();
builder.Services.AddScoped<IAchievementUnlockPort, AchievementUnlockAdapter>();
builder.Services.AddScoped<IPointsAwardPort, PointsAwardAdapter>();
builder.Services.AddScoped<FlowOS.Web.Gamification.GamificationTriggerService>();
// #6533 — LearningPaths' points triggers, moved out of LearningPaths.Infrastructure's deleted
// GamificationPointsAdapter/IPointsPort indirection: the outbox already drains StudentEnrolled/
// StepCompleted/EnrollmentCompleted universally, so Gamification just needs a consumer for each.
// #9975, DEC-139 — each consuming module's consumer of SubjectHidingChanged (it feeds that module's local hidden-actors projection) and the one replay that seeds them all.
builder.Services.AddScoped<FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>();
builder.Services.AddScoped<FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>();
// Registered in the two-argument form and not by factory: the consumer census in docs/architecture/domain-event-outbox.md starts from exactly that form, so a handler registered any other way is one it cannot count.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>();
builder.Services.AddScoped<FlowOS.Web.Hiding.IHidingConsumer>(sp => sp.GetRequiredService<FlowOS.Web.Hiding.SubjectHidingChangedPractitionerHandler>());
builder.Services.AddScoped<FlowOS.Web.Hiding.IHidingConsumer>(sp => sp.GetRequiredService<FlowOS.Web.Hiding.SubjectHidingChangedSchedulingHandler>());
builder.Services.AddScoped<FlowOS.Web.Hiding.HidingProjectionSeeder>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Identity.AccountLockHidingBackfill>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnStudentEnrolledHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnStepCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsOnEnrollmentCompletedHandler>();
// #6571 — the fourth LearningPaths consumer: a withdrawn enrollment's points are reversed (linked entries, ledger append-only).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PointsReversedOnEnrollmentWithdrawnHandler>();

// Cross-module adapters — live in the web host, the only layer that may reference both modules.
builder.Services.AddScoped<IMembershipValidationPort, MembershipValidationAdapter>();
// #10012 — the booking write asks the same hiding read the lists use.
builder.Services.AddScoped<FlowOS.Modules.Booking.Application.Hiding.ISlotHidingGate, FlowOS.Web.Adapters.SlotHidingGate>();
builder.Services.AddScoped<IMembershipConsumePort, MembershipConsumeAdapter>();
// #3120 — consumption at seal. Both seal handlers take this as a REQUIRED dependency, so losing this
// line makes them unresolvable: sealing fails visibly rather than succeeding while charging nobody.
// Outside Development that surfaces at the first seal, not at startup (ValidateOnBuild defaults on
// only in Development) — fail-closed, but at first use.
builder.Services.AddScoped<ISealedVisitConsumptionPort, SealedVisitConsumptionAdapter>();
builder.Services.AddScoped<TeacherVisitRedemption>();
// #3145 — prompts each participant to the closing form when a class seals. Scope-isolated like the
// consumption port above; composes Attendance's seal handlers with Notifications (#1904).
builder.Services.AddScoped<FlowOS.Modules.Attendance.Application.Queries.IClassClosedNotificationPort, ClassClosedNotificationAdapter>();
builder.Services.AddScoped<FlowOS.Modules.Attendance.Application.Queries.IRosterCorrectionNotificationPort, RosterCorrectionNotificationAdapter>();

builder.Services.AddTenantIntegrationAdminAuthorization();
builder.Services.AddFlowOsLocalization();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents()
    // #2933 — the crop hands the framed image back to .NET as base64 over JS interop, and an interop
    // RESULT travels the same SignalR pipe as any other client→server message. The default cap is 32 KB,
    // which no photograph clears: the result is dropped, `InvokeAsync` never completes, and the confirm
    // key stays disabled for ever — no exception, nothing in the log, the button simply dead. That is the
    // symptom #3033 was filed for and only half explained; closing the editor on a refusal was right and
    // could not have helped, because this path never reaches a refusal. Found by pressing the key against
    // a live server: every test passed and every screenshot showed a correct editor.
    // Sized for the control's own 10 MB MaxBytes (PhotoLimits, D52-P7) — base64 costs 4/3 — and guarded by
    // CropInteropMessageSizeTests so the two limits cannot drift apart again.
    .AddHubOptions(options =>
    {
        options.MaximumReceiveMessageSize = 16 * 1024 * 1024;
        // #7540 / DEC-296 — a suspended space's user may look, not act: see SuspendedCircuitHubFilter.
        Microsoft.AspNetCore.SignalR.HubOptionsExtensions.AddFilter<FlowOS.Web.Circuits.SuspendedCircuitHubFilter>(options);
    });
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<FlowOS.Web.Circuits.SuspendedCircuitHubFilter>();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorization(FlowOSAuthorizationPolicies.Configure);
builder.Services.AddSingleton<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, FlowOS.Web.Security.SpaceOwnerAuthorizationHandler>();
builder.Services.AddScoped<FlowOS.Web.Security.ISpaceOwnerGuard, FlowOS.Web.Security.SpaceOwnerGuard>();
builder.Services.AddScoped<FlowOS.Web.Security.ISpaceStaffGuard, FlowOS.Web.Security.SpaceStaffGuard>();
// DEC-281 — the platform terms and policy a guest agrees to by booking.
builder.Services.AddScoped<FlowOS.Web.Booking.IPlatformConsentResolver, FlowOS.Web.Booking.PlatformConsentResolver>();
builder.Services.AddScoped<FlowOS.Web.Booking.IPlatformConsentStanding, FlowOS.Web.Booking.PlatformConsentStanding>();
builder.Services.AddScoped<FlowOS.Web.Access.ISpaceAccessClient, FlowOS.Web.Access.SpaceAccessClient>();
builder.Services.AddScoped<ISuspendedSpaceClient, SuspendedSpaceClient>();
builder.Services.AddScoped<IClientPermissionCheck, ClientPermissionCheck>();
builder.Services.AddScoped<IPlatformAdminGate, PlatformAdminGate>();
builder.Services.AddScoped<IPlatformRoleGate, PlatformRoleGate>();
// #9987 (a DAST finding, #9892) — the session and the antiforgery cookie are Secure wherever the site is served over https (SecureCookiePolicy).
var cookieSecurePolicy = FlowOS.Web.Security.SecureCookiePolicy.For(builder.Environment);
builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = cookieSecurePolicy);
builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.SecurePolicy = cookieSecurePolicy;
    options.LoginPath = "/account/sign-in";
    options.AccessDeniedPath = "/error/403";
    options.ReturnUrlParameter = "returnUrl";
    // #7267 — one session policy for every door, decided here and not at the call sites: most of them pass
    // isPersistent: false and PasskeySignInAsync has no such parameter at all, so a per-site fix would leave the
    // fastest door out. A non-persistent cookie is a browser SESSION cookie, which an installed PWA loses every
    // time the OS reclaims its webview, i.e. on minimize. 30 days, sliding; «sign out» is the shared-device answer.
    options.ExpireTimeSpan = FlowOS.Web.Account.SessionLifetime.Duration;
    options.SlidingExpiration = true;
    // #6673 — a registration intent routes the account that was just created and nobody after it.
    options.Events.OnSigningIn = context =>
    {
        FlowOS.Web.Account.RegistrationIntentCookie.ForgetUnlessNewAccount(context.HttpContext);
        // #11551 — and the same for the page a new account came to the door for.
        FlowOS.Web.Account.RegistrationReturnCookie.ForgetUnlessNewAccount(context.HttpContext);
        context.Properties.IsPersistent = true;
        return Task.CompletedTask;
    };
});
// #5977 — a revoked operator's cookie must stop working on the NEXT request, not after Identity's default
// 30-minute revalidation interval: revoking a platform role updates the security stamp, and this is what makes
// the cookie validator compare it on every request.
builder.Services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(
    options => options.ValidationInterval = TimeSpan.Zero);
builder.Services.AddRadzenComponents();
builder.Services.AddScoped<IWaitlistClient, WaitlistClient>();
builder.Services.AddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();
builder.Services.AddScoped<FlowOS.Web.Offline.IOfflineSnapshotStore, FlowOS.Web.Offline.OfflineSnapshotStore>();
builder.Services.AddScoped<IOnlineJoinClient, OnlineJoinClient>();
// #7675 — the student's note for the leader of the class: written by the student, read by the leader only.
builder.Services.AddScoped<FlowOS.Web.Booking.IBookingStudentNoteClient, FlowOS.Web.Booking.BookingStudentNoteClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IClassRosterClient, FlowOS.Web.Booking.ClassRosterClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IOwnClassRosterClient, FlowOS.Web.Booking.OwnClassRosterClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IOwnClassAddClient, FlowOS.Web.Booking.OwnClassAddClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IOwnClassPaymentClient, FlowOS.Web.Booking.OwnClassPaymentClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.ILeaderAddClient, FlowOS.Web.Booking.LeaderAddClient>();
builder.Services.AddScoped<IRescheduleClient, RescheduleClient>();
builder.Services.AddScoped<ICrmAdminClient, CrmAdminClient>();
builder.Services.AddScoped<FlowOS.Modules.CRM.Application.Commands.IPlatformActorDirectory, FlowOS.Web.Account.PlatformActorDirectory>();
builder.Services.AddScoped<IClientVisitsClient, ClientVisitsClient>();
builder.Services.AddScoped<IClientCardFactsClient, ClientCardFactsClient>();
builder.Services.AddScoped<IClientNoteAccess, ClientNoteAccess>();
builder.Services.AddScoped<IClientMembershipsClient, ClientMembershipsClient>();
builder.Services.AddScoped<IClientAwaitingPaymentClient, ClientAwaitingPaymentClient>();
builder.Services.AddScoped<IScheduleAdminClient, ScheduleAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IMovedClassClient, FlowOS.Web.Scheduling.MovedClassClient>();
builder.Services.AddScoped<ISlotPlaceClient, SlotPlaceClient>();
builder.Services.AddScoped<IStudioInstructorClient, StudioInstructorClient>();
builder.Services.AddScoped<IPublicScheduleClient, PublicScheduleClient>();
builder.Services.AddScoped<IStudioPublicHomeClient, StudioPublicHomeClient>();
builder.Services.AddSingleton<FlowOS.Web.Scheduling.StudioHomeHandoff>();
builder.Services.AddSingleton<FlowOS.Web.Scheduling.StudioHomeBeneathCache>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPublicStudioDirectoryClient, FlowOS.Web.Platform.PublicStudioDirectoryClient>();
builder.Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueClient, FlowOS.Web.ClassCatalogue.ClassCatalogueClient>();
builder.Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks, FlowOS.Web.ClassCatalogue.ClassCatalogueLinks>();
builder.Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCataloguePeers, FlowOS.Web.ClassCatalogue.ClassCataloguePeersReader>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.IConductedClassesClient, FlowOS.Web.Practitioner.ConductedClassesClient>();
builder.Services.AddSingleton<FlowOS.Web.ClassCatalogue.IClassCatalogueIndexMemory, FlowOS.Web.ClassCatalogue.ClassCatalogueIndexMemory>();
builder.Services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueResolver, FlowOS.Web.ClassCatalogue.ClassCatalogueResolver>();
// #10314 — who has a public class in the ±30-day window: the one read behind «may /p and /s be indexed».
builder.Services.AddSingleton<FlowOS.Web.SEO.IPublicClassActivity, FlowOS.Web.SEO.PublicClassActivityReader>();
builder.Services.AddScoped<FlowOS.Web.Platform.INearbyStudioDirectoryClient, FlowOS.Web.Platform.NearbyStudioDirectoryClient>();
builder.Services.AddScoped<IStudentBookingClient, StudentBookingClient>();
builder.Services.AddScoped<FlowOS.Web.Payments.IStudentPaymentHistoryClient, FlowOS.Web.Payments.StudentPaymentHistoryClient>();
builder.Services.AddScoped<IStudentWaitlistClient, StudentWaitlistClient>();
builder.Services.AddScoped<FlowOS.Web.Memberships.IStudentMembershipsClient, FlowOS.Web.Memberships.StudentMembershipsClient>();
builder.Services.AddScoped<WaitlistSeatOfferer>();
builder.Services.AddScoped<IBookingAdminClient, BookingAdminClient>();
// #5622 — the event card's "did you pay for this" mark; a lighter read than EventDetailClient's
// GetBookingPaymentStateAsync (no slot reload per row).
builder.Services.AddScoped<FlowOS.Web.Payments.IBookingPaymentMarkClient, FlowOS.Web.Payments.BookingPaymentMarkClient>();
// #3006 — resolves a booked-for CRM client to the person behind it, for the staff paths that never see a
// PlatformActorId. Composed in Web because it spans CRM and Scheduling (#1904).
builder.Services.AddScoped<FlowOS.Web.Booking.SlotInstructorBookerCheck>();
// #3067 — resolves a slot's start for the booking paths that hold only a SlotId, so the past-class guard
// measures against a server-resolved instant rather than one the caller supplied.
builder.Services.AddScoped<FlowOS.Web.Booking.SlotStartLookup>();
builder.Services.AddScoped<FlowOS.Web.Booking.ISlotFormatLookup, FlowOS.Web.Booking.SlotFormatLookup>();
builder.Services.AddScoped<FlowOS.Web.Booking.UsableMembershipLookup>();
// #3257 — per-discipline free-trial eligibility, composed across Payments/Booking/Scheduling in the host.
builder.Services.AddScoped<FlowOS.Web.Booking.TrialEligibilityLookup>();
// DEC-133 (#5894) — the CRM client a booking resolves is built from the account, not from claims.
builder.Services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup, FlowOS.Web.Booking.LinkedClientCommandLookup>();
builder.Services.AddScoped<FlowOS.Web.Account.IAccountIdentityReader, FlowOS.Web.Account.AccountIdentityReader>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IEventDetailClient, FlowOS.Web.Scheduling.EventDetailClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IBookingPersonalLinkClient, FlowOS.Web.Booking.BookingPersonalLinkClient>();
// #6523 Part 3 — the Blazor-Server-side counterpart of VenuelessBookingEndpoints.cs's own minimal-API route.
builder.Services.AddScoped<FlowOS.Web.Booking.IVenuelessBookingClient, FlowOS.Web.Booking.VenuelessBookingClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.ActorSlotBooker>();
builder.Services.AddScoped<FlowOS.Web.Memberships.TeacherAbonementForBooking>();
// #6336 — the checkout step for the Telegram bot and the public JSON booking API.
builder.Services.AddScoped<FlowOS.Web.Payments.SelfServiceBookingCheckout>();
builder.Services.AddScoped<IMembershipAdminClient, MembershipAdminClient>();
builder.Services.AddScoped<IMembershipUsageClient, MembershipUsageClient>();
builder.Services.AddScoped<IMembershipSaleClient, MembershipSaleClient>();
builder.Services.AddScoped<FlowOS.Web.Payments.IMembershipExtensionPaymentClient, FlowOS.Web.Payments.MembershipExtensionPaymentClient>();
// #3741 — the storefront membership-purchase surface (/s/{Slug}/buy/{PlanId}). Composes Platform, Memberships,
// CRM and Payments for one page; every operation runs in its own child scope (ADR-0014).
builder.Services.AddScoped<IMembershipPurchaseClient, MembershipPurchaseClient>();
// #11551 — /gift/{Code}: the activation of a gift and the brake on its anonymous lookup.
builder.Services.AddScoped<IGiftRedemptionClient, GiftRedemptionClient>();
builder.Services.AddSingleton<GiftLinkRateLimiter>();
builder.Services.AddScoped<IPaymentAdminClient, PaymentAdminClient>();
builder.Services.AddScoped<IStudentPaymentMethodsClient, StudentPaymentMethodsClient>();
// #4638 — the one policy that decides whether a payment bills a CRM client or its linked platform actor.
builder.Services.AddScoped<FlowOS.Web.Payments.IPaymentPayerResolver, FlowOS.Web.Payments.PaymentPayerResolver>();
builder.Services.AddScoped<FlowOS.Web.Student.IStudentClient, FlowOS.Web.Student.StudentClient>();
builder.Services.AddScoped<FlowOS.Web.Student.IAccountContactClient, FlowOS.Web.Student.AccountContactClient>();
builder.Services.AddScoped<FlowOS.Web.Student.ITrustReflectionClient, FlowOS.Web.Student.TrustReflectionClient>();
builder.Services.AddScoped<IPractitionerClient, PractitionerClient>();
// #12147 layer 3 — the «Шукаю» form (D52-X63): its reads and the one write, each in a scope of its own (ADR-0014).
builder.Services.AddScoped<FlowOS.Web.Relationships.ISeekFormClient, FlowOS.Web.Relationships.SeekFormClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IPublicDemandClient, FlowOS.Web.Relationships.PublicDemandClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IPublicTeacherSeekClient, FlowOS.Web.Relationships.PublicTeacherSeekClient>();
builder.Services.AddScoped<FlowOS.Web.Leasing.IPublicHallDemandClient, FlowOS.Web.Leasing.PublicHallDemandClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.SeekMatchSweep>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IMySeekRequestsClient, FlowOS.Web.Relationships.MySeekRequestsClient>();
// #12147 layer 20 — «Усі дати ›» of a class of a series (boards DetailSeries, DetailSeriesDates).
builder.Services.AddScoped<FlowOS.Web.Relationships.ISeriesDatesClient, FlowOS.Web.Relationships.SeriesDatesClient>();
builder.Services.AddScoped<FlowOS.Web.LearningPaths.IPlanSeriesClient, FlowOS.Web.LearningPaths.PlanSeriesClient>();
builder.Services.AddScoped<FlowOS.Web.LearningPaths.IPlanStartClient, FlowOS.Web.LearningPaths.PlanStartClient>();
// D52-V2a (#9982) — the teacher's own visibility checklist and their new bookings by first source.
builder.Services.AddScoped<FlowOS.Web.Practitioner.ITeacherVisibilityClient, FlowOS.Web.Practitioner.TeacherVisibilityClient>();
builder.Services.AddScoped<FlowOS.Web.Profile.IStudentProfileChecklistClient, FlowOS.Web.Profile.StudentProfileChecklistClient>();
builder.Services.AddScoped<FlowOS.Web.Profile.IProfileReminderClient, FlowOS.Web.Profile.ProfileReminderClient>();
builder.Services.AddScoped<FlowOS.Web.Payments.IOnlinePaymentLimitReminderClient, FlowOS.Web.Payments.OnlinePaymentLimitReminderClient>();
builder.Services.AddScoped<FlowOS.Web.Billing.IProCardMissingRowClient, FlowOS.Web.Billing.ProCardMissingRowClient>();
builder.Services.AddScoped<IPractitionerDisciplineDetailClient>(sp => (PractitionerClient)sp.GetRequiredService<IPractitionerClient>());
builder.Services.AddScoped<ITeacherActivationClient, TeacherActivationClient>();
builder.Services.AddScoped<IPractitionerBookingPolicyClient, PractitionerBookingPolicyClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IClassDefaultsClient, FlowOS.Web.Scheduling.ClassDefaultsClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IOnlineWeekQuotaClient, FlowOS.Web.Scheduling.OnlineWeekQuotaClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.EventWizardSession>();
builder.Services.AddScoped<FlowOS.Web.Profile.IPersonAvatarClient, FlowOS.Web.Profile.PersonAvatarClient>();
builder.Services.AddScoped<FlowOS.Web.Profile.IProfileHeroClient, FlowOS.Web.Profile.ProfileHeroClient>();
builder.Services.AddScoped<FlowOS.Web.Profile.IPastClassClient, FlowOS.Web.Profile.PastClassClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.IHostPaymentClient, FlowOS.Web.Practitioner.HostPaymentClient>();
builder.Services.AddScoped<FlowOS.Web.Payments.ITerminalReturnClient, FlowOS.Web.Payments.TerminalReturnClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.ITeacherPaymentClient, FlowOS.Web.Practitioner.TeacherPaymentClient>();
builder.Services.AddScoped<FlowOS.Web.Memberships.ITeacherMembershipPlansClient, FlowOS.Web.Memberships.TeacherMembershipPlansClient>();
builder.Services.AddScoped<FlowOS.Web.Memberships.ITeacherGiftClient, FlowOS.Web.Memberships.TeacherGiftClient>();
builder.Services.AddScoped<FlowOS.Web.Memberships.ITeacherGiftSalesClient, FlowOS.Web.Memberships.TeacherGiftSalesClient>();
builder.Services.AddScoped<FlowOS.Web.Memberships.ITeacherMembershipSalesClient, FlowOS.Web.Memberships.TeacherMembershipSalesClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.IHostCalendarClient, FlowOS.Web.Practitioner.HostCalendarClient>();
builder.Services.AddScoped<IDiscoverClient, DiscoverClient>();
builder.Services.AddScoped<ITrustLedgerClient, TrustLedgerClient>();
builder.Services.AddScoped<FlowOS.Web.People.IPeopleClient, FlowOS.Web.People.PeopleClient>();
builder.Services.AddScoped<FlowOS.Web.People.IMyTeachersClient, FlowOS.Web.People.MyTeachersClient>();
builder.Services.AddScoped<FlowOS.Web.Student.IContactSharingClient, FlowOS.Web.Student.ContactSharingClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IContactAskClient, FlowOS.Web.Relationships.ContactAskClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IContactAskAnswerClient, FlowOS.Web.Relationships.ContactAskAnswerClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IContactOfferClient, FlowOS.Web.Relationships.ContactOfferClient>();
builder.Services.AddScoped<FlowOS.Web.Student.IBookingContactClient, FlowOS.Web.Student.BookingContactClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ITeacherStudentEdgeClient, FlowOS.Web.Relationships.TeacherStudentEdgeClient>();
builder.Services.AddSingleton<FlowOS.Web.Relationships.TeacherInvitationRateLimiter>();
builder.Services.AddScoped<FlowOS.Web.Account.InvitationLandingResolver>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ITeacherStudentInvitationClient, FlowOS.Web.Relationships.TeacherStudentInvitationClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ISessionInterestClient, FlowOS.Web.Relationships.SessionInterestClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ISpaceSessionRequestClient, FlowOS.Web.Relationships.SpaceSessionRequestClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ISpaceDemandClient, FlowOS.Web.Relationships.SpaceDemandClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ISpaceTeacherSeekClient, FlowOS.Web.Relationships.SpaceTeacherSeekClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ISpaceLeadClient, FlowOS.Web.Relationships.SpaceLeadClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ITeacherSeekInboxClient, FlowOS.Web.Relationships.TeacherSeekInboxClient>();
builder.Services.AddScoped<FlowOS.Web.Leasing.IHallSeekOfferClient, FlowOS.Web.Leasing.HallSeekOfferClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.TeacherSeekReach>();
builder.Services.AddScoped<FlowOS.Web.Relationships.TeacherSeekSweep>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IFollowedPractitionersClient, FlowOS.Web.Relationships.FollowedPractitionersClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.IProposeSessionClient, FlowOS.Web.Relationships.ProposeSessionClient>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ProposeSessionState>();
builder.Services.AddScoped<FlowOS.Web.Relationships.ICollaborationRecommendationClient, FlowOS.Web.Relationships.CollaborationRecommendationClient>();
// #6234 — an unanswered request whose window has passed stops counting against the spam cap.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.SessionInterestExpiryWorker>(
    "relationships-session-interest-expiry", FlowOS.Web.Relationships.SessionInterestExpiryWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherSeekExpiryWorker>(
    "relationships-teacher-seek-expiry", FlowOS.Web.Relationships.TeacherSeekExpiryWorker.SweepInterval);
// #12320 — a teacher's «Шукаю зал» request nobody withdrew stops showing to hosts after its 30 days.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Leasing.HallSeekExpiryWorker>(
    "leasing-hall-seek-expiry", FlowOS.Web.Leasing.HallSeekExpiryWorker.SweepInterval);
// #7558 — an announced legal version becomes the one in force at its date.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Legal.LegalDocumentActivationWorker>(
    "legal-document-activation", FlowOS.Web.Legal.LegalDocumentActivationWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Memberships.MembershipGiftExpiryWorker>(
    "memberships-gift-expiry", FlowOS.Web.Memberships.MembershipGiftExpiryWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.CollaborationRecommendationExpiryWorker>(
    "relationships-collaboration-recommendation-expiry", FlowOS.Web.Relationships.CollaborationRecommendationExpiryWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.ContactRequestExpiryWorker>(
    "relationships-contact-request-expiry", FlowOS.Web.Relationships.ContactRequestExpiryWorker.SweepInterval);
// #12603 (D52-X88) — a teacher gift order nobody confirmed lapses after seven days.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Memberships.TeacherGiftOrderLapseWorker>(
    "memberships-teacher-gift-order-lapse", FlowOS.Web.Memberships.TeacherGiftOrderLapseWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Memberships.TeacherGiftExpiryWorker>(
    "memberships-teacher-gift-expiry", FlowOS.Web.Memberships.TeacherGiftExpiryWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.SeekMatchWorker>(
    "relationships-seek-match", FlowOS.Web.Relationships.SeekMatchWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherSeekMatchWorker>(
    "relationships-teacher-seek-match", FlowOS.Web.Relationships.TeacherSeekMatchWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.ContactOfferWorker>(
    "relationships-contact-offer", FlowOS.Web.Relationships.ContactOfferWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Relationships.TeacherInvitationRetentionWorker>(
    "relationships-teacher-invitation-retention", FlowOS.Web.Relationships.TeacherInvitationRetentionWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.NotificationRetentionWorker>(
    "notifications-retention", FlowOS.Web.Notifications.NotificationRetentionWorker.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.RefundOwedActionItemBackfillWorker>(
    "refund-owed-action-item-backfill", FlowOS.Web.Notifications.ActionItems.RefundOwedActionItemBackfillWorker.SweepInterval);
builder.Services.AddScoped<FlowOS.Modules.Scheduling.Application.Commands.IConfidentialClassDefaults, FlowOS.Web.Scheduling.ConfidentialClassDefaults>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.ConfidentialClassStamper>();
builder.Services.AddScoped<FlowOS.BuildingBlocks.Infrastructure.Outbox.IOutboxEventHandler, FlowOS.Web.Scheduling.ConfidentialClassAudienceHandler>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Scheduling.ConfidentialDefaultBackfillWorker>(
    "confidential-default-backfill", FlowOS.Web.Scheduling.ConfidentialDefaultBackfillWorker.SweepInterval);
builder.Services.AddScoped<ICollaborationClient, CollaborationClient>();
builder.Services.AddScoped<IInstructorInvitationClient, InstructorInvitationClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.ILeaderInviteClient, FlowOS.Web.Practitioner.LeaderInviteClient>();
builder.Services.AddScoped<FlowOS.Modules.Practitioner.Application.Commands.IInstructorInvitationDelivery, InstructorInvitationDelivery>();
builder.Services.AddScoped<FlowOS.Web.Leasing.IRentChargeClient, FlowOS.Web.Leasing.RentChargeClient>();
builder.Services.AddScoped<FlowOS.Web.Leasing.IHostLeaseClient, FlowOS.Web.Leasing.HostLeaseClient>();
builder.Services.AddScoped<FlowOS.Web.Leasing.IRentalTermsClient, FlowOS.Web.Leasing.RentalTermsClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.IPremisesHallCreator, FlowOS.Web.Practitioner.PremisesHallCreator>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.IPremisesSpaceCreator, FlowOS.Web.Practitioner.PremisesSpaceCreator>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();
// #7342 — Leasing asks which halls a studio holds (to count the rentable ones against its plan); Scheduling answers.
builder.Services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IStudioHallDirectory, FlowOS.Web.Leasing.StudioHallDirectory>();
builder.Services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IHallRentalRequesterGate, FlowOS.Web.Leasing.HallRentalRequesterGate>();
builder.Services.AddScoped<FlowOS.Web.Leasing.CancelHallRentalOperation>();
// #7361 — a teacher's search for a free hall across studios (Web composes Platform + Leasing + Scheduling).
builder.Services.AddScoped<FlowOS.Web.Leasing.FindFreeHallsHandler>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.IFindHallClient, FlowOS.Web.Leasing.FindHallClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.IHallSeekMatchCardClient, FlowOS.Web.Leasing.HallSeekMatchCardClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.IHallSeekClient, FlowOS.Web.Leasing.HallSeekClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.IRentHallClient, FlowOS.Web.Leasing.RentHallClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.ISpaceHallsClient, FlowOS.Web.Leasing.SpaceHallsClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.ISpaceHallSeekClient, FlowOS.Web.Leasing.SpaceHallSeekClient>();
builder.Services.AddSingleton<FlowOS.Web.Leasing.IHallBusyClient, FlowOS.Web.Leasing.HallBusyClient>();
// #7337 — Leasing asks whether a hall's window is free of the studio's own classes; Scheduling answers (Web composes both).
builder.Services.AddScoped<FlowOS.Modules.Leasing.Application.Queries.IHallWindowAvailability, FlowOS.Web.Leasing.HallWindowAvailability>();
builder.Services.AddScoped<FlowOS.Modules.Scheduling.Application.Queries.IHallRentalClosure, FlowOS.Web.Leasing.HallRentalClosure>();
builder.Services.AddScoped<FlowOS.Modules.Scheduling.Application.Queries.ISlotBookedCountReader, FlowOS.Web.Scheduling.SlotBookedCountReader>();
builder.Services.AddScoped<IPractitionerScheduleClient, PractitionerScheduleClient>();
builder.Services.AddScoped<IAttendanceAdminClient, AttendanceAdminClient>();
// #6362 — add a person to a class by their phone + a code they say aloud (canon: EventDetail → Adding a person by phone).
builder.Services.AddScoped<FlowOS.Web.Attendance.IConductorPhoneAddClient, FlowOS.Web.Attendance.ConductorPhoneAddClient>();
builder.Services.AddScoped<FlowOS.Web.Attendance.IWalkInPaymentClient, FlowOS.Web.Attendance.WalkInPaymentClient>();
builder.Services.AddScoped<FlowOS.Web.Attendance.IWalkInAdmissionClient, FlowOS.Web.Attendance.WalkInAdmissionClient>();
builder.Services.AddScoped<FlowOS.Web.Attendance.IWalkInUnmarkedClient, FlowOS.Web.Attendance.WalkInUnmarkedClient>();
// #6443 — resolves an admin-picked class occurrence to a ClassPaymentSubject for /admin/payments/checkout.
builder.Services.AddScoped<FlowOS.Web.Payments.IClassCheckoutClient, FlowOS.Web.Payments.ClassCheckoutClient>();
// #6488 — lists an admin-picked client's own placed-but-unsettled Shop orders for /admin/payments/checkout.
builder.Services.AddScoped<FlowOS.Web.Payments.IShopOrderCheckoutClient, FlowOS.Web.Payments.ShopOrderCheckoutClient>();
// #10670 — «Посилання на оплату»: the one place a payment link is made (the sheet; the old page «Нова оплата» is removed in the next layer).
builder.Services.AddScoped<FlowOS.Web.Payments.IPayLinkClient, FlowOS.Web.Payments.PayLinkClient>();
builder.Services.AddSingleton<FlowOS.Web.Attendance.ConductorPhoneAddRateLimiter>();
// #3110 — projects a sealed class's outcome into the feed (viewer's own mark / host's count). Scope-
// isolated (ADR-0014): it opens fresh child scopes, so it never shares the circuit's DbContext.
builder.Services.AddScoped<FlowOS.Web.Attendance.ISlotAttendanceProjectionClient, FlowOS.Web.Attendance.SlotAttendanceProjectionClient>();
// #3142 — classes become facts by the clock. The sweeper (scoped, resolved per tick) opens an occurrence
// with the Host part Pending for a just-started published class; the hosted service is the timer around
// it. Behind ClassLifecycleOptions.AutoOpenEnabled (default OFF) so it ships dark and is enabled per env.
builder.Services.Configure<FlowOS.Web.Attendance.ClassLifecycleOptions>(
    builder.Configuration.GetSection(FlowOS.Web.Attendance.ClassLifecycleOptions.SectionName));

// #4151 — the owner-supplied prices and merchant requisites behind the public /pricing page. Absent
// configuration is a supported state, not a misconfiguration: the page renders its no-price form. A
// PRESENT but malformed one is not, and ValidateOnStart is what makes that fail the host instead of
// the render — /pricing is anonymous, so a lazy binding error would be a 500 on a public page.
builder.Services.AddOptions<FlowOS.Web.Account.VerificationStandOptions>()
    .Bind(builder.Configuration.GetSection(FlowOS.Web.Account.VerificationStandOptions.SectionName));
builder.Services.AddOptions<FlowOS.Web.Pricing.PricingCatalogueOptions>()
    .Bind(builder.Configuration.GetSection(FlowOS.Web.Pricing.PricingCatalogueOptions.SectionName))
    .ValidateOnStart();
builder.Services.AddSingleton<
    Microsoft.Extensions.Options.IValidateOptions<FlowOS.Web.Pricing.PricingCatalogueOptions>,
    FlowOS.Web.Pricing.PricingCatalogueOptionsValidator>();
builder.Services.AddScoped<FlowOS.Web.Attendance.ITenantHostResolver, FlowOS.Web.Attendance.IdentityTenantHostResolver>();
builder.Services.AddScoped<FlowOS.Web.Attendance.ITenantHostLister, FlowOS.Web.Attendance.IdentityTenantHostResolver>();
builder.Services.AddScoped<FlowOS.Web.Attendance.ClassLifecycleSweeper>();
// #7347 — moves a class whose alarm outlasted the space's threshold. Behind AlarmTransferOptions.Enabled (default OFF): nothing raises an alarm until #7348.
builder.Services.Configure<FlowOS.Web.Scheduling.AlarmTransferOptions>(
    builder.Configuration.GetSection(FlowOS.Web.Scheduling.AlarmTransferOptions.SectionName));
builder.Services.AddScoped<FlowOS.Web.Scheduling.AlarmTransferSweeper>();
// #10378 / DEC-409 — the consumer of the alarm state: once a minute, the classes of the spaces in an alarm go into it and out of it. Behind Release.Integrations.AirAlarmSource.
builder.Services.AddScoped<FlowOS.Web.Scheduling.AlarmConsumerSweeper>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.ISpaceAlarmNearClient, FlowOS.Web.Scheduling.SpaceAlarmNearClient>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Scheduling.AlarmConsumerService>(
    "scheduling-alarm-consumer",
    sp => sp.GetRequiredService<IOptions<FlowOS.Modules.Integrations.Infrastructure.AirAlarm.AirAlarmOptions>>().Value.ConsumerInterval);

builder.Services.AddHeartbeatWorker<FlowOS.Web.Scheduling.AlarmTransferService>(
    "scheduling-alarm-transfer",
    sp => sp.GetRequiredService<IOptions<FlowOS.Web.Scheduling.AlarmTransferOptions>>().Value.PollInterval);

// The interval is resolved from options, not from a literal here: ClassLifecycleOptions.PollInterval is
// configurable, and a staleness threshold derived from the default would be wrong wherever it is overridden.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Attendance.ClassLifecycleService>(
    "attendance-class-lifecycle",
    sp => sp.GetRequiredService<IOptions<FlowOS.Web.Attendance.ClassLifecycleOptions>>().Value.PollInterval);
// #5624 — reminds the teacher (2h) then teacher+host (24h) of a class that ended but was never closed,
// then goes quiet and hands off to OccurrenceTimeoutService. BookingHostRecipientResolver/
// RequestNotificationHandler are already registered above/below respectively.
builder.Services.AddScoped<FlowOS.Web.Notifications.IStudioLessSenderNameResolver, FlowOS.Web.Notifications.StudioLessSenderNameResolver>();
builder.Services.AddScoped<FlowOS.Web.Attendance.UnclosedOccurrenceReminderSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Attendance.UnclosedOccurrenceReminderService>(
    "attendance-unclosed-occurrence-reminder",
    FlowOS.Web.Attendance.UnclosedOccurrenceReminderService.SweepInterval);
// #5623 — the first of three reminders in epic #5591: a person booked on an upcoming class is reminded
// 24h and 2h before it starts. Same shape as the sweeper/service pair above.
builder.Services.AddScoped<FlowOS.Web.Notifications.ClassWhereLine>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ParticipantReminderSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ParticipantReminderService>(
    "notifications-participant-reminder", FlowOS.Web.Notifications.ParticipantReminderService.SweepInterval);
builder.Services.AddScoped<INotificationsAdminClient, NotificationsAdminClient>();
builder.Services.AddScoped<IHiddenBannerClient, HiddenBannerClient>();
builder.Services.AddScoped<IPersonalNotificationsClient, PersonalNotificationsClient>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.IActionItemsClient, FlowOS.Web.Notifications.ActionItems.ActionItemsClient>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.IMergeDoublePaidClient, FlowOS.Web.Notifications.ActionItems.MergeDoublePaidClient>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.IClassMoneyClient, FlowOS.Web.Notifications.ActionItems.ClassMoneyClient>();
// #7459 (A6) — the «Вхідні» conversations, composed with names and the space's authority.
builder.Services.AddScoped<FlowOS.Web.Conversations.IConversationsClient, FlowOS.Web.Conversations.ConversationsClient>();
builder.Services.AddScoped<FlowOS.Web.Conversations.ITeamChatClient, FlowOS.Web.Conversations.TeamChatClient>();
builder.Services.AddScoped<FlowOS.Web.Conversations.ITeamChatSettingsClient, FlowOS.Web.Conversations.TeamChatSettingsClient>();
builder.Services.AddScoped<FlowOS.Web.Conversations.ISendToBookedClient, FlowOS.Web.Conversations.SendToBookedClient>();
builder.Services.AddScoped<FlowOS.Web.Conversations.IOwnClassBroadcastClient, FlowOS.Web.Conversations.OwnClassBroadcastClient>();
builder.Services.AddScoped<FlowOS.Modules.Conversations.Application.IClassBroadcastAuthority, FlowOS.Web.Conversations.ClassBroadcastAuthority>();
builder.Services.AddScoped<FlowOS.Web.Conversations.IUserTemplatesClient, FlowOS.Web.Conversations.UserTemplatesClient>();
builder.Services.AddScoped<NotificationReadSignal>();
builder.Services.AddScoped<FlowOS.Web.Feed.IFeedReadState, FlowOS.Web.Feed.FeedReadState>();
// #2907 — one human-label resolver shared by the inbox and the «Сповіщення» feed cell (§8: no raw key to UI).
builder.Services.AddScoped<FlowOS.Web.Notifications.INotificationLabelResolver, FlowOS.Web.Notifications.NotificationLabelResolver>();
// #2876 — first-run "next step" nudge seeder, invoked from MainLayout after the active facet resolves.
builder.Services.AddScoped<FlowOS.Web.Notifications.FirstRunNudgeService>();
builder.Services.AddScoped<IContentAdminClient, ContentAdminClient>();
builder.Services.AddScoped<IPublicContentClient, PublicContentClient>();
builder.Services.AddScoped<IPlatformContentAdminClient, PlatformContentAdminClient>();
builder.Services.AddScoped<IPublicPlatformContentClient, PublicPlatformContentClient>();
builder.Services.AddScoped<IPublicLegalDocumentClient, PublicLegalDocumentClient>();
builder.Services.AddScoped<ILegalDocumentAdminClient, LegalDocumentAdminClient>();
builder.Services.AddScoped<IShopAdminClient, ShopAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IBookingWidgetSettingsClient, FlowOS.Web.Booking.BookingWidgetSettingsClient>();
builder.Services.AddScoped<FlowOS.Web.Presentation.IPosterClient, FlowOS.Web.Presentation.PosterClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IStudioPublicLinkClient, FlowOS.Web.Booking.StudioPublicLinkClient>();
// ADR-0024 §3 — the one resolver SecurityHeadersMiddleware asks before it lets a studio's site frame the widget.
builder.Services.AddSingleton<FlowOS.Web.Embed.IEmbedFrameAncestors, FlowOS.Web.Embed.EmbedFrameAncestors>();
builder.Services.AddScoped<IPublicShopClient, PublicShopClient>();
builder.Services.AddScoped<ITelegramAdminClient, TelegramAdminClient>();
builder.Services.AddScoped<IPublicCalendarFeedClient, PublicCalendarFeedClient>();
builder.Services.AddScoped<IPractitionerGoogleCalendarClient, PractitionerGoogleCalendarClient>();
builder.Services.AddScoped<IStudioSettingsClient, StudioSettingsClient>();
builder.Services.AddScoped<FlowOS.Web.Components.Shared.ICoverFocusClient, FlowOS.Web.Components.Shared.CoverFocusClient>();
builder.Services.AddScoped<FlowOS.Web.Settings.ISpaceSettingsFactsClient, FlowOS.Web.Settings.SpaceSettingsFactsClient>();
builder.Services.AddScoped<FlowOS.Web.Overview.ISpaceOverviewClient, FlowOS.Web.Overview.SpaceOverviewClient>();
builder.Services.AddScoped<FlowOS.Web.Overview.ITeacherOverviewClient, FlowOS.Web.Overview.TeacherOverviewClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.ISpaceAlarmClient, FlowOS.Web.Scheduling.SpaceAlarmClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.ISpaceTaughtDisciplinesClient, FlowOS.Web.Scheduling.SpaceTaughtDisciplinesClient>();
builder.Services.AddScoped<IHostingRequestClient, HostingRequestClient>();
builder.Services.AddScoped<ISubstitutionClient, SubstitutionClient>();
builder.Services.AddScoped<IPremisesClient, PremisesClient>();
builder.Services.AddScoped<FlowOS.Web.Studios.HostProvisioning>();
// #5242 — LearningPaths clients, scope-isolated (ADR-0014); their surface callers land in #4900's C3/C5/C6.
builder.Services.AddScoped<ILearningPathClient, LearningPathClient>();
builder.Services.AddScoped<FlowOS.Web.Gamification.IRewardRulesClient, FlowOS.Web.Gamification.RewardRulesClient>();
// #6305 — the owner-scoped lesson source for the editor's picker and AddStepAsync's DEC-146 rule-3 guard.
builder.Services.AddScoped<ILearningPathStepContent, LearningPathStepContent>();
builder.Services.AddScoped<IEnrollmentClient, EnrollmentClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.IClassInvitationClient, FlowOS.Web.Booking.ClassInvitationClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.ITransferProposalClient, FlowOS.Web.Booking.TransferProposalClient>();
builder.Services.AddScoped<FlowOS.Web.Booking.ITeacherInvitationClient, FlowOS.Web.Booking.TeacherInvitationClient>();
// #3221 (3184a) — the subject's own «Підписка» read (platform subscription). Scope-isolated (ADR-0014): the
// settings body shares the circuit's PlatformDbContext with its sibling bodies + the shell's gate query.
builder.Services.AddScoped<FlowOS.Web.Billing.ISubscriptionBillingClient, FlowOS.Web.Billing.SubscriptionBillingClient>();
// #5363 — the subject's own «Документи до підпису» section on the same body: the only caller of
// StartSigningSessionCommand/SubmitSignedArtifactCommand. Scope-isolated for the same #2453 reason.
builder.Services.AddScoped<FlowOS.Web.Billing.ISigningClient, FlowOS.Web.Billing.SigningClient>();
// #4890 — the acceptance snapshot a purchase records. Registered HERE, not in PlatformInfrastructure,
// because it is the only place ContentHub (publisher) and Platform (subscription) are both visible.
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Billing.IAcceptedTermsResolver,
    FlowOS.Web.Billing.AcceptedTermsResolver>();
// #6035 — the licence-contract text a signing request pins, for the same ContentHub/Platform-visibility
// reason as IAcceptedTermsResolver immediately above.
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Subscriptions.ILicenceContractTextResolver,
    FlowOS.Web.Billing.LicenceContractTextResolver>();
// #3111 — the sign-up list with contacts. Scope-isolated like StudioSettingsClient (ADR-0014): it is
// opened from EventDetail, which already has its own reads in flight on the circuit's DbContext.
builder.Services.AddScoped<FlowOS.Web.Scheduling.ISignUpListClient, FlowOS.Web.Scheduling.SignUpListClient>();
builder.Services.AddScoped<IIntegrationsAdminClient, IntegrationsAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Integrations.ISpaceAlarmSourceClient, FlowOS.Web.Integrations.SpaceAlarmSourceClient>();
// #10258 (G4) — the space's Google Business Profile: preview, import into the space page, booking link. Scope-isolated per operation (ADR-0014).
builder.Services.AddScoped<IGoogleBusinessImportClient, GoogleBusinessImportClient>();
builder.Services.AddScoped<IPaymentProviderConnectionsClient, PaymentProviderConnectionsClient>();
builder.Services.AddScoped<ITenantPaymentSettingsClient, TenantPaymentSettingsClient>();
builder.Services.AddScoped<IPractitionerPaymentRulesClient, PractitionerPaymentRulesClient>();
builder.Services.AddScoped<FlowOS.Web.Privacy.IPrivacyRequestClient, FlowOS.Web.Privacy.PrivacyRequestClient>();
// #3860 — the PlatformAdmin operator queue; separate from the self-service client above because every
// read on it names other people.
builder.Services.AddScoped<FlowOS.Web.Privacy.IPrivacyRequestAdminClient, FlowOS.Web.Privacy.PrivacyRequestAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IEmptinessCalculator, FlowOS.Web.Platform.EmptinessCalculator>();
builder.Services.AddScoped<FlowOS.Web.Platform.IUsersAdminClient, FlowOS.Web.Platform.UsersAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IStudiosAdminClient, FlowOS.Web.Platform.StudiosAdminClient>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IStudioOwnerNameReader, FlowOS.Web.Platform.StudioOwnerNameReader>();
builder.Services.AddScoped<FlowOS.Modules.Conversations.Application.ISupportOperatorNameReader, FlowOS.Web.Conversations.SupportOperatorNameReader>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IOperatorSupportMessenger, FlowOS.Web.Platform.OperatorSupportMessenger>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.IOperatorSupportThreads, FlowOS.Web.Platform.OperatorSupportThreads>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPractitionersAdminClient, FlowOS.Web.Platform.PractitionersAdminClient>();
// #5988 — cross-tenant notification failures and SMS issuance for /platform/notifications.
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformNotificationsAdminClient, FlowOS.Web.Platform.NotificationsOperabilityAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformNotificationDeliveryClient, FlowOS.Web.Platform.PlatformNotificationDeliveryClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformWeekClient, FlowOS.Web.Platform.PlatformWeekClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformAttentionClient, FlowOS.Web.Platform.PlatformAttentionClient>();
// #5989 — cross-tenant integration failures and this process's worker heartbeats for /platform/integrations.
builder.Services.AddScoped<FlowOS.Web.Account.ISignInProviderAvailability, FlowOS.Web.Account.SignInProviderAvailability>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformIntegrationsAdminClient, FlowOS.Web.Platform.IntegrationsOperabilityAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformProvidersClient, FlowOS.Web.Platform.PlatformProvidersClient>();
builder.Services.Configure<FlowOS.Web.Platform.PlatformIntegrationsOptions>(builder.Configuration.GetSection(FlowOS.Web.Platform.PlatformIntegrationsOptions.SectionName));
// DEC-321 (#7585 layer 4) — the platform bot's «Перевірити зʼєднання»; the monobank and SMS probes are the Platform module's own.
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.PlatformAdmin.Connections.IProviderConnectionProbe, FlowOS.Web.Platform.TelegramConnectionProbe>();
// #5976 / DEC-141 — the operator account controls. The notifier lives in Web because it owns the channels
// (SMTP, the platform Telegram bot); the handler that needs it is registered beside it so a host that never
// wires one cannot resolve the handler at all.
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Identity.IAccountLockNotifier, FlowOS.Web.Platform.AccountLockNotifier>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Identity.ITelegramKeyBinding, FlowOS.Web.Platform.TelegramKeyBinding>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Identity.AccountControlHandler>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Identity.ReviewAccountHandler>();
// #5975, action A / DEC-137 — the account merge.
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Merges.MergeAccountsHandler>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Merges.ReleaseEmptyDuplicateHandler>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Hiding.CatalogueHideHandler>();
builder.Services.AddSingleton<FlowOS.Web.Platform.SupportContactResolver>();
builder.Services.AddScoped<FlowOS.Web.Platform.AccountLockMessageComposer>();
// #5976 / DEC-141 §6 — how fast a security-stamp rotation («sign out everywhere», an operator lock) is noticed:
// a cookie is re-checked against the account at most this often (Identity's default is 30 MINUTES, which
// would leave a locked person signed in for half an hour), and an open Blazor circuit re-checks on the same
// beat. The price is one account read per session per interval, accepted in the decision.
builder.Services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(
    o => o.ValidationInterval = FlowOS.Web.Security.FlowOSRevalidatingAuthenticationStateProvider.Interval);
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider,
    FlowOS.Web.Security.FlowOSRevalidatingAuthenticationStateProvider>();
// #5976 — the choke point every sign-in door funnels through; registered AFTER Identity's own so it wins.
builder.Services.AddScoped<Microsoft.AspNetCore.Identity.SignInManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser>, FlowOS.Web.Account.FlowOSSignInManager>();
builder.Services.AddScoped<FlowOS.Web.Account.IKnownDeviceSignInRecorder, FlowOS.Web.Account.KnownDeviceSignInRecorder>();
builder.Services.AddScoped<FlowOS.Web.Platform.IOperatorAuditAdminClient, FlowOS.Web.Platform.OperatorAuditAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IMetricsAdminClient, FlowOS.Web.Platform.MetricsAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformRolesAdminClient, FlowOS.Web.Platform.PlatformRolesAdminClient>();
// #4076 — the PlatformAdmin operator queue for conversion leads, same split shape as the privacy pair
// above: no self-service client exists on the other side because a lead has no account to view it from.
builder.Services.AddScoped<FlowOS.Web.Platform.IConversionLeadAdminClient, FlowOS.Web.Platform.ConversionLeadAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.IFeedbackAdminClient, FlowOS.Web.Platform.FeedbackAdminClient>();
builder.Services.AddScoped<FlowOS.Web.Platform.ISupportInboxAdminClient, FlowOS.Web.Platform.SupportInboxAdminClient>();
builder.Services.AddSingleton<FlowOS.Web.WhatsNew.IChangelogSource>(
    new FlowOS.Web.WhatsNew.EmbeddedChangelogSource(typeof(Program).Assembly));
builder.Services.AddHostedService<FlowOS.Web.WhatsNew.ReleasePublicationWorker>();
// #9893 (D52-H3) — the help centre: articles embedded from docs/help/articles, pictures + marker rectangles from the capture run's manifest in wwwroot.
// An article that names a release flag (`flag:`) is published only where the flag is on; an unknown name publishes nothing.
builder.Services.AddSingleton<FlowOS.Web.Help.IHelpCatalogue>(sp =>
{
    var gate = sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
    return new FlowOS.Web.Help.EmbeddedHelpCatalogue(typeof(Program).Assembly,
        name => FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.All.FirstOrDefault(f => f.Name == name) is { } flag && gate.IsEnabled(flag));
});
builder.Services.AddSingleton<FlowOS.Web.Guides.IGuideCatalogue>(sp => new FlowOS.Web.Guides.EmbeddedGuideCatalogue(typeof(Program).Assembly, sp.GetService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>()));
builder.Services.AddScoped<FlowOS.Web.Help.HelpSheetState>();
builder.Services.AddSingleton<FlowOS.Web.Help.IHelpShotCatalogue>(sp =>
    new FlowOS.Web.Help.WebRootHelpShotCatalogue(sp.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider));
// #5972 — the platform home's per-queue counts; read-only, each count in its own child scope.
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformWorkQueueClient, FlowOS.Web.Platform.PlatformWorkQueueClient>();
// #4571 — the PlatformAdmin subscription ledger + comp surface. Same split again: the subject's own
// read of its subscription is ISubscriptionBillingClient, and only this one may grant a discount.
builder.Services.AddScoped<FlowOS.Web.Billing.ISubscriptionAdminClient, FlowOS.Web.Billing.SubscriptionAdminClient>();
// #5987 — the stuck-outbox-events page's data door: Support+ list read, Admin-only requeue (DEC-138).
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformOutboxAdminClient, FlowOS.Web.Platform.PlatformOutboxAdminClient>();

// The domain-event outbox (ADR-0015, #2549). One open-generic registration attaches the drain
// interceptor to EVERY DbContext — including ones that do not exist yet — so an aggregate's events
// are written in the aggregate's own transaction and can no longer be silently discarded.
builder.Services.TryAddSingleton(TimeProvider.System);
builder.Services.AddScoped<FlowOS.Web.Media.IMediaReferenceScanner, FlowOS.Web.Media.PostgresMediaReferenceScanner>();
builder.Services.AddScoped<FlowOS.Web.Media.PlatformMediaOrphanSweep>();
builder.Services.AddSingleton<DomainEventOutboxInterceptor>();

// #6980 — release-flag read path: default-off toggles that keep unfinished user-visible behaviour dark.
builder.Services.AddReleaseFlags();

// #4361 (DEC-089) — platform export-signing infrastructure (keypair custody/rotation/verify).
builder.Services.AddPlatformSigning(builder.Configuration);
builder.Services.AddScoped(typeof(IDbContextOptionsConfiguration<>), typeof(OutboxOptionsConfiguration<>));

// The drain (#2550): reads the log and hands each event to whoever subscribes to it.
builder.Services.AddDbContext<OutboxDbContext>(options => options.UseNpgsql(
    builder.Configuration.GetConnectionString("Platform")
    ?? throw new InvalidOperationException("Connection string 'Platform' is required for the outbox drain.")));
builder.Services.AddScoped<OutboxDrainer>();
builder.Services.AddHeartbeatWorker<OutboxDrainWorker>("outbox-drain", OutboxDrainWorker.DrainInterval);
// #7839 (D24-A0-9): the drain wakes on a NOTIFY from the outbox insert trigger instead of waiting out its interval; the
// interval stays as the fallback, so a listener that is down only costs latency.
builder.Services.AddOutboxWake(sp =>
    sp.GetRequiredService<IConfiguration>().GetConnectionString("Platform")
    ?? throw new InvalidOperationException("Connection string 'Platform' is required for the outbox wake listener."));

// #4618 — the interceptor writes a projected record naming the CLIENT it concerns; this pass attaches
// it to the account, out of band, because the lookup cannot happen inside the SaveChanges that wrote
// it. The resolver is the only thing in the system that knows a projected record and a CRM client are
// the same person, which is why it is registered here and nowhere else.
builder.Services.AddScoped<IPersonalDataSubjectResolver, CrmPersonalDataSubjectResolver>();
builder.Services.AddScoped<PersonalDataActorResolver>();
builder.Services.AddScoped<PersonalDataEraser>();
builder.Services.AddHeartbeatWorker<PersonalDataProjectionWorker>(
    "personal-data-projection", PersonalDataProjectionWorker.ResolutionInterval);

// The analytics projection worker (#4149): rolls up the same log into read models for Grafana
// (flowos-ops#1176) and, later, the tenant statistics screen. Not an IOutboxEventHandler — it keeps its
// own cursor over Sequence so a rebuild is a matter of resetting one row, and it covers every event
// type raised rather than only the ones somebody subscribed to.
builder.Services.AddAnalyticsProjection(
    builder.Configuration.GetConnectionString("Platform")
    ?? throw new InvalidOperationException("Connection string 'Platform' is required for the analytics projection worker."));
// #5628 — IndexNow. Inert unless Seo:IndexNow:Key is a well-formed key: the options bind either way, the
// key endpoint is not mapped without one, and the submitter returns before any HTTP call. The two
// handlers are registered unconditionally so that turning the key on is a configuration change and not a
// deployment shape change — a handler that exists and does nothing is cheaper to reason about than a
// registration that silently differs between stands.
// #11962 — conversions counted from the server for visitors who consented (GA4 Measurement Protocol). Inert without
// Analytics:Ga4:MeasurementId and the ApiSecret from the stand's secret store: TryCount answers false and the browser markers count.
builder.Services.Configure<FlowOS.Web.Analytics.Ga4Options>(builder.Configuration.GetSection(FlowOS.Web.Analytics.Ga4Options.SectionName));
// Sent on the shared IDeferredWork queue (#5249), never in the request.
builder.Services.AddSingleton<FlowOS.Web.Analytics.IServerConversions, FlowOS.Web.Analytics.ServerConversions>();
builder.Services.AddSingleton<FlowOS.Web.Analytics.Ga4ConversionSender>();
builder.Services.AddHttpClient(FlowOS.Web.Analytics.Ga4ConversionSender.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));

builder.Services.Configure<FlowOS.Web.SEO.IndexNow.IndexNowOptions>(
    builder.Configuration.GetSection(FlowOS.Web.SEO.IndexNow.IndexNowOptions.SectionName));
builder.Services.AddHttpClient<FlowOS.Web.SEO.IndexNow.IIndexNowSubmitter, FlowOS.Web.SEO.IndexNow.IndexNowSubmitter>(
    http => http.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.TenantContentPagePublishedIndexNowHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.PlatformContentPagePublishedIndexNowHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.SEO.IndexNow.PractitionerProfileActivatedIndexNowHandler>();

// D52-X60a (#12102) — the founder's welcome: queued by the doors that make an account or a role, in the request's language. The account is per stand (env), absent = off.
builder.Services.Configure<FlowOS.Web.Conversations.FounderWelcomeOptions>(
    builder.Configuration.GetSection(FlowOS.Web.Conversations.FounderWelcomeOptions.SectionName));
builder.Services.AddSingleton<FlowOS.Web.Conversations.FounderWelcome>();

// #5617 — FlowOS's own social accounts, linked from the public footer. Bound unconditionally; an unset
// or malformed URL is dropped by the options type itself, so the footer simply carries fewer links
// rather than needing a registration that differs per stand.
builder.Services.Configure<FlowOS.Web.Platform.PublicSocialLinksOptions>(
    builder.Configuration.GetSection(FlowOS.Web.Platform.PublicSocialLinksOptions.SectionName));

builder.Services.AddScoped<IOutboxEventHandler, BookingConfirmedNotificationHandler>();
// D24 / #7349 — «Потребує дії»: the events that create and close an ActionItem.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ActOccurrenceOpenedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OccurrenceSealedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OccurrenceAbandonedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ParticipantMarkedPresentActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundOwedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentMonobankSettledAfterFailureActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentLiqPaySettledAfterFailureActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LateSettlementCreditedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundedManuallyActionItemHandler>();
// #10937 H6 — the over-settled order's item closes when its balance reads zero again (a refund recorded for the difference).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentRefundConfirmedOverSettledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentMovedToOrderOnMergeActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionAcceptedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestConfirmedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallRentalRequestCancelledActionItemHandler>();
// #7422 — the studio's «Підтвердити заняття» ActionItem across the hosting request's lifecycle, and the
// teacher's in-app note of the outcome (confirmed / declined / expired).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestSentActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestConfirmedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotHostingRequestCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionRequestedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionAcceptedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SubstitutionExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceAdministratorInvitedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceInvitationAcceptedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SpaceInvitationWithdrawnActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskOpenedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactAskExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestAcknowledgedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestWithdrawnActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SessionRequestBookedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SeekMatchActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekRespondedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferMadeActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferBookedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekOfferClosedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestWithdrawnOfferItemsHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestExpiredOfferItemsHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekHallAvailableActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestWithdrawnMatchItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestExpiredMatchItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.HallSeekRequestBookedMatchItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekClosedByRentalHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekReopenedByRefusalHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekWithdrawnActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.TeacherSeekExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SeekMatchNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallSeekHallAvailableNotificationHandler>();
builder.Services.AddScoped<FlowOS.Web.Leasing.HallSeekMatchService>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekOnHallOpenedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.HallSeekOnRentalCancelledHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallSeekOfferMadeNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.SeekMatchBookedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferMadeActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferOpenedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ContactOfferExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedClassInvitationActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationWithdrawnActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingInvitationExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferProposedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedTransferProposalActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferWithdrawnActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingTransferExpiredActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotLeaderReplacedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.SlotLeaderCannotComeActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestConfirmedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestDeclinedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotHostingRequestExpiredNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.WaitlistPromotionDeclinedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.BookingConfirmedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnBookingConfirmedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnBookingCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.JoinOnlineOnClassCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnSlotLeaderReplacedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnBookingCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LeaderChangedOnClassCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LowAttendanceOnClassCancelledActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.LowAttendanceOnBookingConfirmedActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnClassMovedPendingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnNewTimeChosenActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MovedClassOnClassCancelledActionItemHandler>();
// #8950 / INV-SCH-020 — «Додайте адресу заняття» for an in-person class with no studio and no place: opened by the clock behind Release.Scheduling.ClassPlaceItem,
// closed by the place being set or the class being cancelled.
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.ClassPlaceItemSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.ClassPlaceItemService>(
    "notifications-class-place-item", FlowOS.Web.Notifications.ActionItems.ClassPlaceItemService.SweepInterval);
// #7921 / DEC-362 — «Walk-in без відмітки»: a walk-in booking left without a mark ten minutes after it was made, asked of the host by the clock. Dark behind Release.Attendance.WalkInUnmarkedItem.
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemService>(
    "notifications-walk-in-unmarked-item", FlowOS.Web.Notifications.ActionItems.WalkInUnmarkedItemService.SweepInterval);
// D52-B1 / #10300 — «Скасувати, якщо мало записів»: the clock that checks a class at its moment, behind Release.Scheduling.MinBookingsCancel.
builder.Services.AddScoped<FlowOS.Web.Scheduling.MinBookingsCancelSweeper>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.LowAttendanceWarningSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Scheduling.MinBookingsCancelService>(
    "scheduling-min-bookings-cancel", FlowOS.Web.Scheduling.MinBookingsCancelService.SweepInterval);
builder.Services.AddHeartbeatWorker<FlowOS.Web.Scheduling.LowAttendanceWarningService>(
    "scheduling-low-attendance-warning", FlowOS.Web.Scheduling.LowAttendanceWarningService.SweepInterval);
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassService>(
    "notifications-payment-awaiting-past-class", FlowOS.Web.Notifications.ActionItems.PaymentAwaitingPastClassService.SweepInterval);
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemService>(
    "notifications-practitioner-money-space-items", FlowOS.Web.Notifications.ActionItems.PractitionerMoneySpaceItemService.SweepInterval);
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ClassPlaceOnPlaceSetActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.ClassPlaceOnClassCancelledActionItemHandler>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ActionItems.PaymentAwaitingResolver>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OrderCreatedPaymentAwaitingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentCompletedPaymentAwaitingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.MonobankPaymentCompletedPaymentAwaitingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PosChargeCompletedPaymentAwaitingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.PaymentAcceptedPaymentAwaitingActionItemHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ActionItems.OrderVoidedPaymentAwaitingActionItemHandler>();

// #7452 (A3, ADR-0026) — live signals: a data-free «something changed» from an outbox handler to the screens of the
// person it concerns. One broker for the process, one facade per circuit (so a screen can only listen for its own
// person), and the circuit handler that re-reads everything after a reconnect and unsubscribes on close.
builder.Services.AddSingleton<FlowOS.Web.LiveSignals.LiveSignalBroker>();
builder.Services.AddSingleton<FlowOS.BuildingBlocks.Application.LiveSignals.ILiveSignals>(sp => sp.GetRequiredService<FlowOS.Web.LiveSignals.LiveSignalBroker>());
builder.Services.AddScoped<FlowOS.Web.LiveSignals.CircuitLiveSignals>();
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.LiveSignals.LiveSignalsCircuitHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.InboxChangedOnNotificationRequestedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.EventSoundOnNotificationRequestedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.ActionItemChangedOnActionItemChangedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.ConversationMessageOnMessageSentHandler>();
// #9400 — the other subscriber of MessageSent: a web push to the person written to (or to a space's owner and administrators).
builder.Services.AddScoped<FlowOS.Web.Notifications.IMessagePushContent, FlowOS.Web.Notifications.MessagePushContent>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ConversationMessagePushHandler>();
// #9400 — the team chat's own push: only to a person the author mentioned.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeamMentionPushHandler>();
// #9400 — and for a person who chose «усі»: every team message.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeamMessagePushHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LiveSignals.TeamMessagePostedSignalHandler>();
// #3645 — the studio side of the same event: nobody on the host/instructor side was told a booking
// happened until this. Second subscriber to BookingCreated, alongside the client's own receipt.
builder.Services.AddScoped<IOutboxEventHandler, BookingHostNotifiedNotificationHandler>();
// DEC-133 (#5894) — a phone-keyed account books without an email and is then asked, once, to add one.
builder.Services.AddScoped<IOutboxEventHandler, AddEmailNudgeOnBookingHandler>();
// Shared by both host-facing booking handlers so the recipient chain cannot drift between them (#3871).
builder.Services.AddScoped<BookingHostRecipientResolver>();
// #3893 — shared by all three host-facing handlers: which channels can actually reach the recipient. A
// channel the host never connected used to get a request row that could only fail, three retries deep,
// on every notification — measured 4-of-4 on staging.
builder.Services.AddScoped<HostChannelReachability>();
// D52-X25/X26 (#11364) — the push request for the host-side matters, asked of PushEventCatalog.
builder.Services.AddScoped<HostPushRequester>();
builder.Services.AddScoped<FlowOS.Web.Payments.PayerPushActorResolver>();
// #2559 — a cancelled booking offers its seat to the queue, and the person it went to is told. Two
// reactions, not one: a failed message must not un-promote them, and must not promote the next one.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.WaitlistPromotionOnCancellationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, WaitlistPromotedNotificationHandler>();
// #5953 — HostLeaseProposed had ZERO consumers: a practitioner offered a hall was told nowhere.
builder.Services.AddScoped<IOutboxEventHandler, HostLeaseProposedNotificationHandler>();
// #11645 — the teacher is told a rental they asked for is confirmed (the offer notification above is for a real proposal only).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.HallRentalConfirmedNotificationHandler>();
// #6233 — SessionInterestRequested had ZERO consumers: a practitioner asked for a session was told nowhere.
// InApp on the event; Email is the delayed fallback for a notification nobody read (owner ruling 2026-09-25).
builder.Services.AddScoped<IOutboxEventHandler, SessionInterestRequestedNotificationHandler>();
// #6796 — SessionInterestAcknowledged had ZERO consumers: the student whose proposal was accepted heard nothing. InApp
// only — an answered request has no open question for a delayed Email to chase.
builder.Services.AddScoped<IOutboxEventHandler, SessionInterestAcknowledgedNotificationHandler>();
builder.Services.AddScoped<SessionInterestEmailFallbackSweeper>();
builder.Services.AddHeartbeatWorker<SessionInterestEmailFallbackService>(
    "notifications-session-interest-email-fallback", SessionInterestEmailFallbackService.SweepInterval);
// #6777 — CollaborationRecommended had ZERO consumers: the person a recommendation is addressed to heard nothing, and
// there is deliberately no inbox. InApp on the event to the practitioner or to every host of the studio; Email is the
// delayed fallback for a card nobody opened while the recommendation is still Open (the session-interest shape).
builder.Services.AddScoped<CollaborationRecommendationAddressingResolver>();
builder.Services.AddScoped<IOutboxEventHandler, CollaborationRecommendedNotificationHandler>();
builder.Services.AddScoped<CollaborationRecommendationEmailFallbackSweeper>();
builder.Services.AddHeartbeatWorker<CollaborationRecommendationEmailFallbackService>(
    "notifications-collaboration-recommendation-email-fallback", CollaborationRecommendationEmailFallbackService.SweepInterval);
// #3250 — audit trail for trial-policy create/change (money-adjacent governance), the first consumer of
// TrialClassPolicySet.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.TrialClassPolicyAuditHandler>();
// DEC-069 (#3415) — cancelling a paid booking now records a refund-owed obligation instead of leaving
// the money silently kept. Second subscriber to BookingCancelled, alongside the waitlist promotion.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnBookingCancellationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.OneClassMembershipOnBookingCancellationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.LateCancelVisitOnBookingCancellationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.TeacherLateCancelVisitOnBookingCancellationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.FreeClassMembershipOnRewardRuleGrantedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentReminderRequestedHandler>();
// #3871 — the studio side of BookingCancelled: until this, a seat was seen to be taken and never seen to
// come back.
//
// Used to be registered last of the three BookingCancelled subscribers, and that order used to be
// load-bearing: OutboxDrainer ran every subscriber for one message inside a single try, so a throwing
// handler skipped every handler registered after it. OutboxDrainer now isolates each subscriber's
// failure (#5262) — a throwing handler no longer denies the event to a co-subscriber — so registration
// order here is no longer a correctness requirement, only reading order.
builder.Services.AddScoped<IOutboxEventHandler, BookingHostCancellationNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, MinBookingsCancelledNotificationHandler>();
// #6553 — the fourth subscriber to BookingCancelled: the person the booking was FOR, who until this had no
// consumer addressing them at all.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingParticipantCancellationNotificationHandler>();
// #7902 — the people booked into a class that was moved online are told (ScheduleUpdated reaches no person).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassMovedOnlineNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingInvitationDeclinedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingInvitationExpiredNotificationHandler>();
// D52-X69 item 5 (#12188) — the space that proposed to move a person is told once when the person kept the booking or did not answer.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferProposedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferDeclinedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.BookingTransferExpiredNotificationHandler>();
// #7786 (D50-S2) — a class cancelled tells its queue quietly, in the app only.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.WaitlistClassCancelledNotificationHandler>();
// D52-X39e (#11551) — the buyer of a gift is told in the app that it was activated.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.MembershipGiftActivatedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeacherGiftActivatedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.MembershipGiftIssuedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.TeacherGiftLapsedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.SlotLeaderReplacedNotificationHandler>();
builder.Services.AddScoped<FlowOS.Web.Notifications.ClassMoveBookedNotifier>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassMovedPendingNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassNewTimeChosenNotificationHandler>();
// #8129 — the time, place or price of a class changed: every person booked before the change is told once per channel (in-app + e-mail).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ClassTermsChangedNotificationHandler>();
// #6126 — the notification half of epic #6122: a host-added walk-in (linked or DEC-057 surrogate) who
// carries a phone number is a roster change the studio would not otherwise see until the class closed.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.AttendanceHostRegisteredParticipantNotificationHandler>();
// #8656 — the studio hears that a present student's visit was not drawn at seal.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.VisitDrawFailedHostAlertHandler>();
// #6976 slice 2 — ReleaseNotePublished (slice 1's publication event) had no consumer: a published window was
// readable on the What's New page but nobody was told. This handler fans it out role-scoped and in-app,
// behind the default-off Release.Delivery.ReleaseNotifications flag. The recipient resolver is the one Web
// class that reads Identity for the roster (IdentityPlatformAdminResolver's sibling).
builder.Services.AddScoped<FlowOS.Web.Platform.IReleaseAudienceRecipientResolver, FlowOS.Web.Platform.IdentityReleaseAudienceRecipientResolver>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.ReleaseNotePublishedNotificationHandler>();
// #3699 — the race-independent twin of the handler above: fires after Order.Void's own commit and
// re-reads settlements fresh, so it catches a payment that settled between the void's read and its
// commit (and every other future path that voids an order), not only the cancellation-vs-callback race
// this was found from.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnOrderVoidedHandler>();
// #3821 — the mirror of the line above, and the half it cannot cover. That handler sweeps the settlements
// an order ALREADY had when it was voided; these fire when money lands AFTERWARDS, which nothing re-read.
// Registered for every settlement event because the window belongs to the ORDER's state, not to how the
// money was collected: cash recorded against a voided order strands a client as thoroughly as a late card
// callback does.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentCompletedOnVoidedOrderHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentAcceptedOnVoidedOrderHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MonobankPaymentCompletedOnVoidedOrderHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PosChargeCompletedOnVoidedOrderHandler>();
// #8657 — the same question for a membership purchase that was cancelled while its order stayed standing: the
// voided-order handlers above pass such a settlement, and the grant handler refuses to grant it.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentCompletedOnCancelledMembershipPurchaseHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentAcceptedOnCancelledMembershipPurchaseHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PosChargeCompletedOnCancelledMembershipPurchaseHandler>();
// #5625 — reminds the client who abandoned an online checkout: 1h after the attempt, then 12h before the
// booked class starts, then silence. ReconcileMonobankInvoicesHandler is already registered by the
// Payments module (MonobankInvoiceReconciliationWorker's own dependency).
builder.Services.AddScoped<FlowOS.Web.Payments.PaymentReminderSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Payments.PaymentReminderService>(
    "payment-checkout-abandoned-reminder", FlowOS.Web.Payments.PaymentReminderService.SweepInterval);
// #3872 — the studio side of the same four settlement events, and the last leg of epic #3647: until this,
// a client could pay and nobody at the studio was told. Fanned out over all four rather than one, so cash
// is announced exactly as reliably as a card (see PaymentHostNotificationHandler for the decision).
//
// Used to be registered after the money handlers above, and that order used to be load-bearing — same
// rule as the three BookingCancelled subscribers: OutboxDrainer ran every subscriber for one message
// inside a single try with no per-handler isolation, so a throwing handler skipped every handler after
// it. OutboxDrainer now isolates each subscriber's failure (#5262), so this order is no longer a
// correctness requirement, only reading order.
builder.Services.AddScoped<IOutboxEventHandler, PaymentCompletedHostNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, PaymentAcceptedHostNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, MonobankPaymentCompletedHostNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, PosChargeCompletedHostNotificationHandler>();

// #3782 — same four events, registered after them for the same reason: a best-effort over-settled alert
// must never sit ahead of the money/receipt handlers above.
builder.Services.AddScoped<OverSettledOrderActionItemWriter>();
builder.Services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PaidGuestBookingLinkSmsOnPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PaidGuestBookingLinkSmsOnMonobankPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPaymentAcceptedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, OverSettledOrderOnMonobankPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, OverSettledOrderOnPosChargeCompletedHandler>();

// #5886 — the mirror-image alert: money is owed BACK to the payer and nobody was told. PaymentRefundOwed
// had no consumer at all, and MonobankPaymentSettledAfterFailure/LiqPayPaymentSettledAfterFailure (the
// late-success-after-a-failure case, on each rail) land the row in RefundOwed without ever raising
// PaymentRefundOwed — see PaymentRefundOwedHostAlertHandler's class remarks.
builder.Services.AddScoped<IOutboxEventHandler, PaymentRefundOwedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, MonobankPaymentSettledAfterFailureHostAlertHandler>();
builder.Services.AddScoped<IOutboxEventHandler, LiqPayPaymentSettledAfterFailureHostAlertHandler>();
// D52-X73 п. 1 (#12415) — the bank returned more than was asked: one line in the space's «Події».
builder.Services.AddScoped<IOutboxEventHandler, PaymentRefundOverpaidNotificationHandler>();

// #3478 — the order exists from the moment the obligation does (a confirmed booking on a priced,
// non-membership class), not from the first attempt to pay it.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderOnBookingConfirmedHandler>();
// #6088 / #5950 (owner ruling) — the shop-order twin: a placed shop order provisions a Payments order the
// same way a confirmed booking does, and cancelling it records a refund-owed obligation if it was already
// settled, mirroring PaymentRefundOwedOnBookingCancellationHandler above.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderPlacedProvisionsPaymentsOrderHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnShopOrderCancellationHandler>();
// #4626 / DEC-098 — Scheduling's local projection of Leasing's live host grants, the read slot creation
// consults instead of asking Leasing at request time.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.LeasedHostGrantOnLeaseActivatedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.LeasedHostGrantOnLeaseEndedHandler>();
// #4647 / DEC-094 rule 5 — the rent a rented occurrence owes the venue. The raiser reads the grant the
// projection above keeps, so it never asks Leasing anything at drain time; the canceller is its other
// half, because a cancelled occurrence never happened and so was never owed for (DEC-096).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnScheduleCreatedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnClassCancelledHandler>();
// #7387 / DEC-237 — a rental is billed once, for its window, at confirmation; the free-cancel rule runs on the rental's cancellation.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnHallRentalConfirmedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Leasing.RentChargeOnHallRentalCancelledHandler>();
// #3639 — the first Payments-to-Booking reaction: an expired online payment (tenant policy Required +
// ReleaseOnExpiry) releases the seat it was holding instead of leaving it occupied forever.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnPaymentExpiryHandler>();
// #6591 — a cancelled class cancels its bookings, which is what fires the refund and the participant notice.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CancelBookingsOnClassCancelledHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.HoldOccurrenceOnClassAlarmEnteredHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.MarkOccurrenceMovedOnClassMovedPendingHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.AbandonActOnClassCancelledHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.ReleaseOccurrenceOnClassAlarmEndedHandler>();
// #8668 — and its queue closes, so the expiry sweep never re-offers a seat of a class that will not happen.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CloseWaitlistOnClassCancelledHandler>();
// #8667 — a client who books a slot directly leaves its queue, so the next seat is not offered to someone who holds one.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.CloseWaitlistEntryOnBookingConfirmedHandler>();
// #7369 (DEC-233) — a participant who opened an online class through FlowOS has self-attested their presence.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.SelfAttestOnOnlineJoinedHandler>();
// #3832 — the timeout was only one of the ways an attempt ends with no money. A REFUSED card raised its own
// event and reached nobody here, and the timer could not rescue it either: Payment.Expire() requires
// Pending, so a Failed row never became Expired and the seat stayed held against class capacity forever.
// Per the owner ruling on #3845 the refusal itself is NOT subscribed — it starts a grace window instead,
// and LapseFailedPaymentsHandler raises PaymentAbandonmentLapsed when that window runs out.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnAbandonmentLapseHandler>();
// #5566 — and the case NEITHER of the two above can reach, because both key on a Payment row's transition:
// a confirmed seat whose checkout never started, so no payment row exists for either sweep to predicate on.
// Measured live on production: a Confirmed booking, an order owing the class price, zero payment rows, and
// nothing in the system that would ever look at it again. LapseUnattemptedOrdersCommand (#3988) is the one
// sweep that starts from the ORDER and can therefore see an absence; this acts on what it announces.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.ReleaseSeatOnOrderUnattemptedHandler>();
// #3727 — the /bring-flowos conversion form's ConversionLeadCaptured had zero subscribers: a visitor's
// contact was collected and read by nobody. #3922/#3912 — alerts whoever HOLDS a platform admin role now
// (PlatformAdminAlerter → IPlatformAdminResolver) through the notification pipeline, not the addresses in
// `Platform:Admins`: that key is the seeder's grant-only input, so it records who was once granted the role.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.ConversionLeadNotificationHandler>();
// #4171 — the public /feedback form's FeedbackSubmissionCaptured had zero subscribers: a visitor's
// message was collected and read by nobody. Same PlatformAdminAlerter fan-out as the conversion lead
// directly above.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackSubmissionNotificationHandler>();
// #6977 — the SUBMITTER-facing side: an opted-in submitter (FeedbackSubmission.SubmittedBy, DEC-160) is told
// in-app as their feedback is addressed. The received handler shares FeedbackSubmissionCaptured with the
// admin handler directly above — the drainer dispatches a committed event to every subscriber for its type.
builder.Services.AddScoped<FlowOS.Web.Platform.FeedbackSubmitterNotifier>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackReplyDelivery, FlowOS.Web.Platform.FeedbackReplySender>();
builder.Services.AddScoped<FlowOS.Modules.Platform.Application.Feedback.IFeedbackSpaceHandOver, FlowOS.Web.Platform.FeedbackSpaceHandOver>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackReceivedSubmitterNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackStartedSubmitterNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackIssueLinkedSubmitterNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackResolvedSubmitterNotificationHandler>();
// #6977 released leg — consumes the Releases event ReleaseNotePublished (not a FeedbackSubmission event).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackReleasedSubmitterNotificationHandler>();
// #6995 / DEC-161 — a SECOND, independent subscriber on the same event: a structured Information line the
// Grafana/Loki rule (flowos-ops#2255) routes to #ops-attention. Separate from the admin alerter above so
// the capture signal fires whether or not any admin was reached; the drainer runs both independently.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.FeedbackCapturedObservabilityLogHandler>();
// #4008 — the per-discipline mastery counter behind the avatar aura. OccurrenceSealed is the FIRST
// Attendance event to have any subscriber at all; every occurrence event before this was drained and
// marked handled-with-no-subscriber.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.OccurrenceSealedMasteryHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LearningPaths.OccurrenceSealedPlanStepHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.DisciplineAddedMasteryHandler>();
// DEC-097 — a second, independent subscriber on OccurrenceSealed: appends the append-only
// TeacherClientAct chain a teacher's portable client relationships are derived from (#4546).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.OccurrenceSealedTeacherClientActHandler>();
// #7398 / DEC-248 item 8 — attendance reaches Gamification: every sealed class, and every later change of its presence, reconciles the
// attended-visit ledger, which issues FirstAttendance / TenAttendances and the owner's «N attendances» rules.
builder.Services.AddScoped<FlowOS.Web.Gamification.AttendedVisitsReconciler>();
// #7335 — one person's «Навчання» read (streak, twelve weeks, badges), composed from CRM, LearningPaths and Gamification.
builder.Services.AddScoped<FlowOS.Web.Gamification.PersonAchievementsOverviewReader>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnOccurrenceSealedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnParticipantMarkedPresentHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnOccurrencePresenceCorrectedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.AttendedVisitsOnParticipantRemovedAfterSealHandler>();
// #5160 / DEC-118 / INV-REL-002 — a second, independent subscriber on BookingConfirmed (alongside
// Payments' OrderOnBookingConfirmedHandler): the no-studio ClientBase write for a venue-less booking.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.AddEventParticipantOnVenuelessBookingConfirmedHandler>();
// #4377 — DEC-031/DEC-032: accepting a StudioCollaboration must create/link the StudioInstructor roster
// row the practitioner just consented to. CollaborationActivated had zero subscribers before this.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.CollaborationActivatedInstructorRosterHandler>();
// #4390 — the mirror on the way out: StudioCollaboration.End() raised CollaborationEnded with zero
// subscribers, so a departed teacher's roster row stayed linked/selectable indefinitely.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.CollaborationEndedInstructorUnlinkHandler>();
// #3883 — a GDPR request notified nobody at either end: all four privacy events reached the outbox and
// the drainer marked each handled-with-no-subscriber. The arrival pair alerts whoever currently holds a
// platform admin role (the queue's own audience); the terminal pair tells the person who asked.
builder.Services.AddScoped<FlowOS.Web.Platform.IPlatformAdminResolver, FlowOS.Web.Platform.IdentityPlatformAdminResolver>();
// #3915 — the shared admin fan-out (arrival and reminder), the address read while the account still
// exists, and the sweep that finds a request nobody was told about: one alerted into an empty room, one
// alerted and forgotten, or one created before the consumers above existed.
builder.Services.AddScoped<FlowOS.Web.Platform.IActorAddressResolver, FlowOS.Web.Platform.IdentityActorAddressResolver>();
// #3922 — the fan-out itself is shared by every platform-scoped alert (privacy request, conversion lead).
builder.Services.AddScoped<FlowOS.Web.Platform.PlatformAdminAlerter>();
builder.Services.AddScoped<FlowOS.Web.Privacy.PrivacyRequestAdminAlerter>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Privacy.UnansweredPrivacyRequestSweepWorker>(
    "privacy-unanswered-request-sweep", FlowOS.Web.Privacy.UnansweredPrivacyRequestSweepWorker.SweepInterval);
// #4678 — begins assembly for a DataExport request the outbox never delivered to a subscriber.
builder.Services.AddHeartbeatWorker<FlowOS.Web.Privacy.OrphanedDataExportRequestSweepWorker>(
    "privacy-orphaned-export-request-sweep", FlowOS.Web.Privacy.OrphanedDataExportRequestSweepWorker.SweepInterval);
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportRequestedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.AccountDeletionRequestedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataCorrectionRequestedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCompletedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestRejectedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCancelledNotificationHandler>();
builder.Services.AddScoped<FlowOS.Web.Legal.ILegalVersionAnnouncedRecipientResolver, FlowOS.Web.Legal.LegalVersionAnnouncedRecipientResolver>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Legal.LegalVersionAnnouncedNotificationHandler>();
// DEC-326 (#7594) — a person withdrew their own request: one entry in the operator trail, the person as its actor.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PrivacyRequestCancelledAuditHandler>();
// #5971 / ADR-0022 — legal publish and practitioner suspend live in modules whose DbContext is not the
// Platform one, so their operator audit entry is written from the event they commit, not in their transaction.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.LegalDocumentPublishedAuditHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.NotificationRetriedByOperatorAuditHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.NotificationDiscardedByOperatorAuditHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.OwnDisciplineTakenDownAuditHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.OwnDisciplineTakenDownNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NewSignInNotificationHandler>();
// #5975 — the Telegram-binding revoke (action B) lives in the Telegram module's own DbContext.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Audit.PlatformTelegramBindingRevokedAuditHandler>();
// #4619 — the automated data-export path, choreographed over the outbox: assemble on request, hand the
// link over, record delivery only when the transport accepted the message, and complete the privacy
// request off that. Each hop is its own consumer because each is triggered by a different fact.
//
// The two delivery trackers subscribe to NotificationSent/NotificationFailed, which EVERY notification in
// the platform raises — they read the notification back and return immediately unless it is the
// export-ready one. That is the price of taking the transport's own verdict rather than an enqueue.
builder.Services.AddScoped<FlowOS.Web.Privacy.IAccountProfileSource, FlowOS.Web.Privacy.IdentityAccountProfileSource>();
builder.Services.AddScoped<FlowOS.Web.Privacy.DataExportPackageAssembler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.BeginDataExportPackageAssemblyHandler>();
// Registered under its own concrete type as well (#4678): the sweep worker below resolves it directly
// to reuse the same assembly attempt for a request the outbox never delivered to. A second scoped
// instance per request is a stateless extra allocation, not a correctness issue — the handler carries
// no state between calls.
builder.Services.AddScoped<FlowOS.Web.Privacy.BeginDataExportPackageAssemblyHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageDeliveredHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageUndeliverableHandler>();
// #6412 — the no-address shape of the same outcome: NotificationUndeliverable, not NotificationFailed.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageUndeliverableViaNoAddressHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.CompletePrivacyRequestOnPackageDeliveryHandler>();
// #4417 — the GDPR-erasure-triggered half of the Practitioner Google Calendar revoke flow: reacts to the
// same PrivacyRequestCompleted event above, filtered to AccountDeletion.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PractitionerIntegrationGdprErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationRecommendationErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.ContactRequestErasureHandler>();
// DEC-303 (#7556) — the person's own account: passkeys, tokens, then the tombstone.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.PlatformAccountErasureHandler>();
builder.Services.AddScoped<FlowOS.Web.Privacy.ErasePersonClientsHandler>();
// Zoom Z1 (#10373) — a person Zoom connection and meeting requests go with their account.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ZoomGdprErasureHandler>();
// DEC-377 / #8294 — the person · occurrence read model, Scheduling's side (slice 1).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ScheduleCreatedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ScheduleUpdatedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ClassCancelledOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.SlotInstructorAssignedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.SlotClaimedByPractitionerOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.InstructorActorLinkedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.InstructorActorUnlinkedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.PlatformAccountsMergedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.OccurrenceRelationAccountErasureHandler>();
// ... and the Booking and CRM side (slice 1b): bookings, the queue, an accepted client invitation.
builder.Services.AddScoped<FlowOS.Web.Scheduling.OccurrenceRelationActorResolver>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.OccurrenceRelationRebuilder>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IFollowedOccurrences, FlowOS.Web.Scheduling.FollowedOccurrences>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.PersonOccurrenceReader>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.IEventAccessClient, FlowOS.Web.Scheduling.EventAccessClient>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.BookingConfirmedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.BookingCancelledOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistEntryCreatedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistEntryRemovedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionAcceptedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionDeclinedOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.WaitlistPromotionExpiredOccurrenceRelationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Scheduling.ClientInvitationAcceptedOccurrenceRelationHandler>();
// #7675 — the student's booking note goes with the client (ClientDataErased) and with the account (AccountDeletion).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.BookingStudentNoteClientErasureHandler>();
// #7481 — the teacher's one-time copy of the client's first name goes with the client (INV-REL-004).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.TeacherClientProfileErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Crm.ClientsMergedMoveRowsHandler>();
builder.Services.AddScoped<FlowOS.Web.Crm.MergedDuplicateBookingResolver>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.BookingStudentNoteAccountErasureHandler>();
// #7845 — a deleted account takes its messages: the texts are redacted and the threads become read-only (D24-Q7, D38-D1).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Conversations.ConversationsAccountErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.TelegramAccountErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.MembershipsAccountErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PractitionerProfileAccountErasureHandler>();
builder.Services.AddScoped<FlowOS.Modules.Practitioner.Application.Ports.IPractitionerPhotoFiles, FlowOS.Web.Practitioner.MediaPractitionerPhotoFiles>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnActivated>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnExpired>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerGiftWordsOnRefunded>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnGiftPurchaseCancelled>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftActivated>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftExpired>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftRefunded>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.DeletedBuyerWordsOnTeacherGiftOrderClosed>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NotificationsAccountErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.NotificationsClientErasureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationInvitedSupersedeRecommendationsHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Relationships.CollaborationActivatedSupersedeRecommendationsHandler>();
// #4666 — the same event, filtered the same way, for the data-export archive: an erasure collects it right
// away rather than waiting out its delivery link.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Privacy.DataExportPackageGdprErasureHandler>();
// #4412 — the studio shared Google Calendar sync's outbox consumers: creates a Google event on
// ScheduleCreated, removes it on ClassCancelled. Last of the #4397 tree's four composed inputs
// (#4408/#4409/#4410/#4411).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ScheduleCreatedGoogleCalendarSyncHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ClassCancelledGoogleCalendarSyncHandler>();
// #4438 — ScheduleCreated/ClassCancelled's sibling for an edit: re-pushes a rescheduled/relocated session
// to the same Google event UpdateEventAsync targets via TenantCalendarSyncRecord.GoogleEventId.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Integrations.ScheduleUpdatedGoogleCalendarSyncHandler>();
// #4439 — the retry/backoff scheduler #4412 explicitly left out of scope: a Failed
// TenantCalendarSyncRecord below MaxAttempts otherwise only moves again if its session's outbox event
// happens to be redelivered, which is not guaranteed on any schedule.
builder.Services.AddScoped<FlowOS.Web.Integrations.CalendarSyncRetryJob>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Integrations.CalendarSyncRetryWorker>(
    "calendar-sync-retry", FlowOS.Web.Integrations.CalendarSyncRetryWorker.SweepInterval);
builder.Services.AddScoped<FlowOS.Web.Practitioner.IGoogleMeetClient, FlowOS.Web.Practitioner.GoogleMeetClient>();
// Zoom Z1 (#10373, DEC-410): the Zoom room of an online class and the person's Zoom connection; one operation, one child scope (ADR-0014).
builder.Services.AddScoped<FlowOS.Web.Integrations.IZoomClient, FlowOS.Web.Integrations.ZoomClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.PendingSlotId>();
// #4434 — the practitioner personal Google Calendar's push sync: creates an event on
// SlotInstructorAssigned (once the instructor's platform identity is linked, DEC-032), removes it on
// ClassCancelled. Both outbox event types already have a handler above (the studio shared-calendar
// consumer for ClassCancelled, none yet for SlotInstructorAssigned) — IOutboxEventHandler dispatch is by
// array per event type, so registering a second handler for the same type is additive, not a replacement.
// #4570 — the one-refresh-one-retry wrapper every practitioner-side Google Calendar call goes through:
// a 401 on a token whose stored expiry still looks fine is refreshed once and retried once. Web-layer
// because it composes Integrations' exception type with Practitioner's credential (AGENTS.md).
builder.Services.AddScoped<FlowOS.Web.Practitioner.PractitionerGoogleCalendarCall>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.PractitionerFlowOsCalendar>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.SlotInstructorAssignedPractitionerCalendarSyncHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.ScheduleCreatedStudioLessPractitionerCalendarSyncHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.ClassCancelledPractitionerCalendarSyncHandler>();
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
builder.Services.AddScoped<FlowOS.Web.Telegram.StudioAnnouncementFanOut>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.BookingOpenedStudioAnnouncementHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.ScheduleUpdatedStudioAnnouncementHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.ClassCancelledStudioAnnouncementHandler>();
// #4599 — a multi-occurrence series's own batch event: one message per series instead of one per
// occurrence (CreateSlotSeriesHandler now opens every occurrence silently and raises this once).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.SlotSeriesOpenedStudioAnnouncementHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.BookingCancelledStudioAnnouncementHandler>();
// #6113 — the Telegram-side re-pointing of an account merge, behind the outbox like every other module
// PlatformAccountsMerged reaches (#6090-6095), closing the one deviation flagged in review of PR #6105.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Telegram.PlatformAccountsMergedTelegramBindingHandler>();
// #6090 — the Practitioner module's own step of the same merge: move the retired account's
// PractitionerProfile onto the survivor, or refuse as a conflict if both hold one (DEC-137 §4/§5).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Practitioner.PlatformAccountsMergedPractitionerProfileHandler>();
// DEC-315 item 3 (#7579) — the one SMS to the surviving account's phone after a merge.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.PlatformAccountsMergedSurvivorSmsHandler>();
// #6091 — the CRM module's own step of the same merge: re-point every linked_actor_id row from
// the retired account onto the survivor, per tenant (DEC-137 §4/§6).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.CRM.PlatformAccountsMergedClientLinkHandler>();
// #6093 — the Payments module's own step of the same merge: re-point every order and settlement row
// billed under the retired account's PaymentClientId onto the survivor (DEC-137 §4).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PlatformAccountsMergedPaymentRecordsHandler>();
// #6092 — the Booking module's own step of the same merge: re-point a venue-less (PlatformActor-
// subject) booking's Subject onto the survivor. Client-subject bookings are untouched (#6091 moves
// the CRM Client link they reference; the booking's ClientId never changes).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Booking.PlatformAccountsMergedBookingSubjectHandler>();
// #6092 — the Attendance module's own step of the same merge: re-point every ParticipantPart the
// retired account holds on a still-open (Open/Closing) occurrence onto the survivor. Sealed
// occurrences are out of scope — a sealed act is a published record.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Attendance.PlatformAccountsMergedAttendanceParticipantHandler>();
// #6095 — the Notifications module's own step of the same merge: drop the retired account's
// "actor:<guid>" notification-preference rows outright; the survivor's own preferences are left
// exactly as they were (DEC-137 §4 — the one record type that is neither moved nor conflict-checked).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PlatformAccountsMergedNotificationPreferenceHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Notifications.PlatformAccountsMergedNotificationRecordsHandler>();
// #6305 — the LearningPaths module's own step of the same merge (DEC-146 ended its exemption): move the
// retired account's teacher plans, their enrolments' owner snapshot, and its actor-subject enrolments.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.LearningPaths.PlatformAccountsMergedLearningPathsHandler>();
// DEC-154 item 2 — the Gamification module's own step of the same merge (its exemption ended with the
// GamificationSubject): move the retired actor's achievements, points, grants and a teacher's rewards.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Gamification.PlatformAccountsMergedGamificationHandler>();
// #11580 — the teacher's plans and packages and the gifts a person bought or activated follow them to the surviving account.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Memberships.PlatformAccountsMergedMembershipsHandler>();
// #4435 — the practitioner personal Google Calendar's pull sync: every 15 minutes, reads busy blocks off
// each Connected integration's calendar and persists them; GetPractitionerCalendarConflictsHandler then
// composes those against the practitioner's own Scheduling commitments (read-only conflict surfacing).
// #4486 — the job also now writes each run's busy blocks into Scheduling's PractitionerAvailability
// (UpdateAvailabilityBlocksCommand, #4479), which is what makes #4480's PractitionerAvailabilityGuard
// non-inert. The Q1 scope cut this comment used to describe (no write into Scheduling) is retired.
builder.Services.AddScoped<FlowOS.Web.Practitioner.PractitionerCalendarPullSyncJob>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Practitioner.PractitionerCalendarPullSyncWorker>(
    "practitioner-calendar-pull-sync", TimeSpan.FromMinutes(15));
builder.Services.AddScoped<FlowOS.Web.Practitioner.GetPractitionerCalendarConflictsHandler>();
// #3736 — the membership-purchase twin of OrderOnBookingConfirmedHandler: the order exists from the
// moment the client asks to buy a plan, priced from the purchase's frozen snapshot rather than the live
// plan, which can be repriced or withdrawn before the payment lands.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.OrderOnMembershipPurchaseRequestedHandler>();
// #3738 — the other end of the same purchase: an expired payment abandons the attempt AND voids the
// order it opened, so a cancelled purchase never leaves a live debt behind (owner ruling on #3642).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnPaymentExpiredHandler>();
// #6426 — a REFUSED charge (LiqPay/#3738, Monobank/PrivatBank-terminal POS/#3830) no longer cancels on the
// refusal itself: it starts the same grace window Booking's ReleaseSeatOnAbandonmentLapseHandler gives a
// declined card, so the desk can retry a wrong PIN without a new purchase. Cancelling on the refusal would
// void the order, and a voided order reads as settled — the retry this exists to allow would itself be
// refused with payment.order_already_settled.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnAbandonmentLapsedHandler>();
// #3988 — and the case neither of the two above can reach, because both key on a Payment row's
// transition: a tap whose checkout was REFUSED before any payment row existed (a studio with no usable
// connection). No payment to fail, none to expire, so the purchase stayed Requested and its order live
// with nothing watching either. LapseUnattemptedOrdersCommand announces it; this acts on it.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipPurchaseOnOrderUnattemptedHandler>();
// #3737 — the success end: the money landed, so the client gets an ordinary Membership built from the
// purchase's frozen snapshot. The FIRST consumer of PaymentCompleted in the codebase (#3639).
//
// #3820 — and it is FOUR registrations, not one, because "the money landed" is four events. PaymentCompleted
// is the LiqPay settlement alone; Monobank, staff-recorded cash/comps and the in-person POS charge each
// raise their own, and while only this one was registered those purchases stayed Requested forever with the
// money on the books. Adding a settlement transition to Payment without a line here is that bug again — the
// drainer marks an event with no subscriber handled and says nothing.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnMonobankPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnLateSettlementCreditedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPaymentAcceptedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipOnPosChargeCompletedHandler>();
// D52-X39d (#11551) — the way back of an unactivated gift: its expiry records the money owed to the buyer, and money actually returned makes the gift Refunded.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.PaymentRefundOwedOnMembershipGiftExpiredHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipGiftOnPaymentRefundedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipGiftOnPaymentRefundedManuallyHandler>();
// #9826 (D52-M5) — the payment of a membership EXTENSION: four registrations for the same reason as the four above (a settlement transition without a line here is the bug again).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnLiqPayHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnMonobankHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnAcceptedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.MembershipExtensionPaidOnPosChargeHandler>();
// DEC-148 rule 2 (#6362) — a walk-in's own provider-settled payment stamps their part. THREE registrations, not
// four: PaymentAccepted is the desk marker (cash/comp), the conductor's word, and never wakes a walk-in.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnMonobankPaymentCompletedHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Payments.WalkInOwnPaymentOnPosChargeCompletedHandler>();
// #4631 — the subscription subject's own lifecycle notices, the identical defect shape as #3871/#3872
// (Booking/Payments) found a month later in Platform: until this, the only place a subject learned their
// charge failed, they entered the PastDue grace, or they were suspended was by opening Settings and reading
// SubscriptionSettingsBody.razor's state — a pull, never a push.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionChargeFailedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionSuspendedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionTrialExpiredNotificationHandler>();
// #12093 — a paid period that ended for lack of a card says what a lapsed trial says; three days before, the space is reminded once.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionEndedWithoutCardNotificationHandler>();
builder.Services.AddScoped<FlowOS.Web.Billing.ProCardMissingReminderSweeper>();
builder.Services.AddHeartbeatWorker<FlowOS.Web.Billing.ProCardMissingReminderService>(
    "platform-pro-card-missing-reminder", FlowOS.Web.Billing.ProCardMissingReminderService.SweepInterval);
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDiscountExpiredNotificationHandler>();
// #5985/DEC-140 — the operator lifecycle actions' own notices, same SubscriptionSubjectNotificationHandler
// shape as the four above. CancellationScheduled also covers the pre-existing self-service cancel path
// (RequestSubscriptionCancellationHandler), which raises the identical event and had no notice until now.
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionTrialExtendedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionGraceGrantedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionChargeRetryRequestedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDunningStoppedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionDunningRestartedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionSuspensionLiftedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Platform.TenantSuspendedNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionCancellationScheduledNotificationHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.SubscriptionInvoiceSettlementConfirmedNotificationHandler>();
// #6036 — opens the signing requests #6035's renderer/store exist to serve: the recurring Акт per
// confirmed invoice settlement, and the licence contract on activation (payment follows, never gates,
// the signature — owner ruling on #4507).
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.PeriodActSigningRequestOnSettlementHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Billing.LicenceContractSigningRequestOnActivationHandler>();
builder.Services.AddScoped<FlowOS.Web.Components.ShellGateState>();
builder.Services.AddScoped<FlowOS.Web.Components.ShellSpaceNameState>();
builder.Services.AddScoped<FlowOS.Web.Components.ShellDockState>();
builder.Services.AddScoped<FlowOS.Web.Components.ShellActionsState>();
builder.Services.AddScoped<FlowOS.Web.Components.LauncherMenuCache>();
builder.Services.AddScoped<FlowOS.Web.Components.ShellNotices>();
builder.Services.AddScoped<FlowOS.Web.Notifications.PushAskPrompt>();
builder.Services.AddScoped<FlowOS.Web.Components.SheetHostState>();
// The single answer to "which roles are in effect right now" (#2762) — a facet-scoped surface asks this,
// never the raw claims. Scoped alongside the state it reads.
builder.Services.AddScoped<FlowOS.Web.Components.ActiveFacetRoles>();
// The chosen facet lives on the PERSON, not the circuit (#2583) — a fresh circuit is not a fresh person.
// #5619 — the passkey offer banner's gating (zero passkeys + 7-day dismissal floor) and its dismiss verb.
builder.Services.AddScoped<FlowOS.Web.Account.IPasskeyPromptClient, FlowOS.Web.Account.PasskeyPromptClient>();
builder.Services.AddScoped<FlowOS.Web.WhatsNew.IWhatsNewViewClient, FlowOS.Web.WhatsNew.WhatsNewViewClient>();
// #7293 — the one origin every absolute public link is built from (configured, else the request's).
builder.Services.AddSingleton<FlowOS.Web.Presentation.IPublicOrigin, FlowOS.Web.Presentation.PublicOriginProvider>();
builder.Services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsAutofillDomain, FlowOS.Web.Presentation.SignInSmsAutofillDomain>();
// #5720 — PersonalInfoSettingsBody's social-media-link read/write, off the circuit-scoped DbContext.
builder.Services.AddScoped<FlowOS.Web.Account.IPersonalInfoIdentityClient, FlowOS.Web.Account.PersonalInfoIdentityClient>();
builder.Services.AddScoped<FlowOS.Web.Errors.IErrorPageIdentityClient, FlowOS.Web.Errors.ErrorPageIdentityClient>();
// #2570 — the caller the Telegram module never had: connect (deep link) and disconnect (the revoke
// handler that was registered and called by nobody).
builder.Services.AddScoped<FlowOS.Web.Telegram.ITelegramConnectClient, FlowOS.Web.Telegram.TelegramConnectClient>();
builder.Services.AddScoped<FlowOS.Web.Scheduling.ISpaceMembershipCoverageClient, FlowOS.Web.Scheduling.SpaceMembershipCoverageClient>();
// #3708 — the same caller shape as Telegram above, for the Facebook/Instagram delivery row.
builder.Services.AddScoped<IMessengerConnectClient, MessengerConnectClient>();
builder.Services.AddScoped<IPlatformMessengerConnectClient, PlatformMessengerConnectClient>();
builder.Services.AddScoped<IPractitionerInstagramClient, PractitionerInstagramClient>();
// #3709 — the studio-admin twin: status + disconnect for the tenant's Page connection.
builder.Services.AddScoped<IMessengerAdminClient, MessengerAdminClient>();
// Serializes concurrent entity-picker loads on the per-circuit DbContext (#2015).
builder.Services.AddScoped<FlowOS.Web.Components.Shared.EntityPickerLoadGate>();
builder.Services.AddScoped<FlowOS.Web.Feed.StudentFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.StudentCommitmentFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.StudentQueuedFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.TrustReflectionFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.ClientsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.TeacherCommitmentFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.HostCommitmentFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.TeacherFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.HostFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.IMenuFactsReader, FlowOS.Web.Feed.MenuFactsReader>();
builder.Services.AddScoped<FlowOS.Web.Feed.NewStudentsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.SpacesFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.PaymentsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.TeacherPaymentsFeedSource>();
// «Сторінки»/«Шляхи» feed sources removed with their cells (#6954): the catalogues read their clients
// directly from ContentPagesSettingsBody / LearningPathsSettingsBody in the settings tree now.
builder.Services.AddScoped<FlowOS.Web.Feed.EnrollmentsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.OrdersFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.MembershipsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.HostLeasesFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.CollaborationRequestsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.SessionInterestFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.StudentSessionInterestFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.LeasedHallsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.TrustLedgerFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.SlotsFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.IActiveFeedStore, FlowOS.Web.Feed.DefaultActiveFeedStore>();
// #6172 — the header search; owns a child scope per call, so it never shares the circuit's DbContexts.
builder.Services.AddScoped<FlowOS.Web.Feed.CrossFeedSearch>();
builder.Services.AddSingleton<FlowOS.Web.Feed.IFeedAssistProvider, FlowOS.Web.Feed.RoleBasedFeedAssistProvider>();
builder.Services.AddScoped<FlowOS.Web.Feed.DiscoveryFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.PractitionerDiscoveryFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.FollowedPeopleFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.FollowedStudiosFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Feed.FollowedActorsIntentFeedSource>();
builder.Services.AddScoped<FlowOS.Web.Student.IFollowClient, FlowOS.Web.Student.FollowClient>();
builder.Services.AddScoped<FlowOS.Web.Practitioner.PractitionerGateState>();
builder.Services.AddScoped<FlowOS.Web.Admin.AdminDisciplineGateState>();
builder.Services.AddScoped<IPasswordResetMailer, PasswordResetMailer>();
builder.Services.AddScoped<IPhoneClaimMailer, PhoneClaimMailer>();
builder.Services.AddScoped<IEmailAddCodeMailer, EmailAddCodeMailer>();
builder.Services.AddScoped<IPhoneClaimService, PhoneClaimService>();
builder.Services.AddScoped<IEmailConfirmationMailer, EmailConfirmationMailer>();

// #5249 — the queue that carries the mail and SMS sends of the anonymous auth doors off the request
// thread, so a door's response takes the same time whether or not the identifier it was given exists.
// One object registered three ways on purpose: it IS the queue, it IS the hosted service draining it,
// and both halves must be the same instance or the doors would enqueue into a channel nobody reads.
builder.Services.AddSingleton<DeferredWorkQueue>();
builder.Services.AddSingleton<IDeferredWork>(sp => sp.GetRequiredService<DeferredWorkQueue>());
builder.Services.AddHostedService(sp => sp.GetRequiredService<DeferredWorkQueue>());
builder.Services.AddFlowOsObservability(builder.Configuration);
builder.Services.AddFlowOsSecurity(builder.Configuration);
// #6246 — shared by BookingPage's circuit call and PublicBookingGuestRegisterEndpoints' door; a plain
// singleton rather than an AddRateLimiter policy because the circuit caller has no endpoint to attach one to.
builder.Services.AddSingleton<FlowOS.Web.Booking.PublicBookingPhoneStandingRateLimiter>();
// #6246 — captures the circuit's client IP once, at circuit-open time, for BookingPage's later interactive
// use (HttpContext is gone by then). CircuitHandler registration is app-wide, not per-page.
builder.Services.AddScoped<FlowOS.Web.Booking.PublicBookingCircuitClientIp>();
builder.Services.AddScoped<FlowOS.Web.Geo.VisitorCityHint>();
// #12756 — a subscription checkout's consented analytics visitor, captured at circuit open, and the purchase it becomes once paid.
builder.Services.AddScoped<FlowOS.Web.Analytics.CheckoutConversionVisitor>();
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.Analytics.CheckoutConversionVisitorCaptureHandler>();
builder.Services.AddScoped<IOutboxEventHandler, FlowOS.Web.Analytics.Ga4PurchaseOnSubscriptionCheckoutPaidHandler>();
builder.Services.AddScoped<FlowOS.Web.Geo.IViewerProfileCityClient, FlowOS.Web.Geo.ViewerProfileCityClient>();
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.Booking.PublicBookingCircuitIpCaptureHandler>();
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.Geo.VisitorCityCaptureHandler>();
// #7250 — the framed booking page's language inside its circuit (ADR-0024 §6); inert for every other page.
builder.Services.AddScoped<FlowOS.Web.Embed.EmbedCircuitCulture>();
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.Embed.EmbedCultureCircuitHandler>();
builder.Services.AddScoped<FlowOS.Web.Embed.IBookingWidgetClient, FlowOS.Web.Embed.BookingWidgetClient>();
builder.Services.AddScoped<FlowOS.Web.Embed.IWidgetBookingClient, FlowOS.Web.Embed.WidgetBookingClient>();
// #7239 — counts circuit open/close and connection down/up, and times the gap between the last two.
builder.Services.AddScoped<
    Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
    FlowOS.Web.Observability.CircuitLifecycleHandler>();
builder.Services.AddOutputCache(options =>
{
    // Authenticated tenant reads: see TenantReadCachePolicy — valid only because UseOutputCache() runs after authorization below.
    options.AddPolicy("tenant-products", new FlowOS.Web.Caching.TenantReadCachePolicy(TimeSpan.FromSeconds(60)));
    options.AddPolicy("tenant-schedule", new FlowOS.Web.Caching.TenantReadCachePolicy(TimeSpan.FromSeconds(30)));
    // #3726 — /sitemap.xml is anonymous and identical for every caller, so it varies by nothing a user
    // carries. It does vary by HOST: `Seo:BaseUrl` is configured in staging and production, but falls
    // back to the request's own scheme and host when it is not, and a cache that ignored that would serve
    // one host's absolute URLs to another. Fifteen minutes because the underlying facts — a published
    // page, a studio becoming listable — change on the order of hours, and a crawler that re-fetches
    // sooner is re-fetching for its own reasons, not because we changed.
    // #7631 — the QR files of /s/{slug} and a class: identical for every caller, but the link they encode carries the request's
    // host, so the key varies by host (the same reasoning as `sitemap`). An hour: a slug or a class that disappears
    // answers 404 only after it expires, and the file shows nothing a page does not.
    options.AddPolicy("public-qr", p => p
        .Expire(TimeSpan.FromHours(1))
        .VaryByValue(ctx => new KeyValuePair<string, string>("host", ctx.Request.Host.Value ?? string.Empty)));
    options.AddPolicy("sitemap", p => p
        .Expire(TimeSpan.FromMinutes(15))
        .VaryByValue(ctx => new KeyValuePair<string, string>("host", ctx.Request.Host.Value ?? string.Empty)));
});

// #3345 — staging and prod run behind a Cloudflare Tunnel that terminates TLS and forwards plain
// http to the container, so without this the app believes every request is http and every absolute
// URL it generates is wrong. The visible casualty was Facebook sign-in: the OAuth challenge built
// redirect_uri=http://staging…/signin-facebook and Facebook refused the login outright ("flowos
// isn't using a secure connection"), because Facebook Login has required https redirect URIs since
// 2018. Google sign-in has the same defect; it is only invisible because staging has no Google
// credentials configured.
//
// KnownIPNetworks/KnownProxies must be cleared: cloudflared is a separate container, so the immediate
// peer is a podman-network address that the defaults (loopback only) reject — leaving the header
// silently ignored, which is exactly the failure being fixed. That is safe here because web is
// published on 127.0.0.1:8080 and is reachable only through the tunnel.
//
// XForwardedFor is deliberately NOT processed. It would make the per-IP rate limiters
// (SecurityExtensions: "anonymous", "conversion") partition on a caller-supplied header, i.e.
// bypassable by anyone who sets it. They are wrong today in the opposite, fail-closed direction —
// every visitor shares the tunnel's IP, so the caps apply globally — which is a separate fix
// (must read the tunnel's own CF-Connecting-IP, not an arbitrary X-Forwarded-For).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

// Every registered DbContext type, read off the service collection AFTER the modules have registered
// theirs. Discovered rather than listed so a new module's context cannot be silently unchecked — the
// coverage-gap shape #3948 found for workers (FlowOS#4975).
var dbContextTypes = builder.Services
    .Select(d => d.ServiceType)
    .Where(t => t.IsClass && !t.IsAbstract && typeof(DbContext).IsAssignableFrom(t))
    .Distinct()
    .OrderBy(t => t.Name, StringComparer.Ordinal)
    .ToList();

// Resolved from the real container, never from a BuildServiceProvider() inside registration: that
// builds a SECOND container whose singletons are not the app's (ASP0000).
builder.Services.AddSingleton(sp => new FlowOS.Web.Observability.PendingMigrationsHealthCheck(
    dbContextTypes, sp.GetRequiredService<IServiceScopeFactory>()));

builder.Services.AddHealthChecks()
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

var app = builder.Build();
// #10222 / DEC-401 — `review-account create|revoke` is an operator command run INSIDE the image (flowos-ops#2735), not a route: the
// host is built, the one command runs, and the process exits before anything listens. Never reachable over HTTP.
if (FlowOS.Web.Account.ReviewAccountCommand.Handles(args))
{
    Environment.ExitCode = await FlowOS.Web.Account.ReviewAccountCommand.RunAsync(app.Services, args, Console.In, Console.Out, Console.Error);
    return;
}

// #8027 — one line about who this host may write to, so a mis-set switch shows in the log of the first start and not in somebody's inbox.
app.Logger.LogInformation("{EmailRecipientPolicy}", FlowOS.Modules.Notifications.Infrastructure.Email.EmailRecipientPolicyStartupLog.Describe(
    app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<FlowOS.Modules.Notifications.Infrastructure.Email.EmailOptions>>().Value.RecipientPolicy));

// Compute the static-asset cache-bust token from the deployed asset bytes (see AssetVersion / #1796).
FlowOS.Web.AssetVersion.Initialize(app.Environment);

// Migrations apply automatically in dev/container, and on demand in staging/production when the
// deploy command sets FLOWOS_APPLY_MIGRATIONS=true (ADR-0008: migrations are part of the deploy,
// not a separate SDK step — the runtime image has no EF tooling). Idempotent; safe to re-run.
var isLocalEnvironment = app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Container");
var applyMigrations = isLocalEnvironment
    || string.Equals(Environment.GetEnvironmentVariable("FLOWOS_APPLY_MIGRATIONS"), "true", StringComparison.OrdinalIgnoreCase);

if (applyMigrations)
{
    await using var scope = app.Services.CreateAsyncScope();
    var sp = scope.ServiceProvider;

    await sp.GetRequiredService<PlatformDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<IntegrationsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<SchedulingDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<BookingDbContext>().Database.MigrateAsync();

    // Workaround: #1104 — backfill per-schema history tables from public.__EFMigrationsHistory
    // for databases created before #1101 moved these three modules off the shared history table.
    await MigrationHistoryBackfill.RunAsync(
        sp.GetRequiredService<CrmDbContext>(),
        sp.GetRequiredService<AttendanceDbContext>(),
        sp.GetRequiredService<NotificationsDbContext>());

    await sp.GetRequiredService<CrmDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<AttendanceDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<NotificationsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<MembershipsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<PaymentsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<GamificationDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<ShopDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<PractitionerDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<ContentHubDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<ContentHubPlatformDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<TelegramDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<LearningPathsDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<RelationshipsDbContext>().Database.MigrateAsync();
    // #3837 — added five days after the module's InitialSchema was written (#3718). The migration existed
    // the whole time and simply had no caller, so messenger.* was never created on any environment; the
    // crash surfaced only when #3708 put an unconditional Messenger row in the shared settings component,
    // which every account opens. This list is hand-maintained, which is the actual defect —
    // MigrationsAreAppliedForEveryRegisteredContextTests now fails the build when a context is missing
    // from it, so the next module cannot repeat this.
    await sp.GetRequiredService<MessengerDbContext>().Database.MigrateAsync();
    // #4149 — AnalyticsDbContext owns its own migration (its rollup tables exist nowhere else), so it
    // belongs in this hand-maintained list like every other context that does — see #3837 above for
    // what happens to a migration with no caller.
    await sp.GetRequiredService<AnalyticsDbContext>().Database.MigrateAsync();
    // #4625 — the Leasing context (DEC-096/DEC-098). Hand-maintained list, guarded by
    // MigrationsAreAppliedForEveryRegisteredContextTests since #3837.
    await sp.GetRequiredService<LeasingDbContext>().Database.MigrateAsync();
    // #7449 — the Conversations context (ADR-0025). Hand-maintained list, guarded by
    // MigrationsAreAppliedForEveryRegisteredContextTests since #3837.
    await sp.GetRequiredService<ConversationsDbContext>().Database.MigrateAsync();
    // #3128/#6142 — the contact-disclosure audit control's own context. Same hand-maintained list, same
    // guard.
    await sp.GetRequiredService<ComplianceDbContext>().Database.MigrateAsync();
    await sp.GetRequiredService<DeveloperPlatformDbContext>().Database.MigrateAsync();

    // #5405 — bring every stored PhoneNumber to AccountPhoneKey's canonical form. Runs after the
    // migrations because it is a data fix, and before seeding so a seeded row cannot be measured as
    // legacy. Idempotent, and conservative: a value the key type refuses, or one whose canonical form
    // another account already holds, is logged and left for a person.
    await LegacyPhoneNumberNormalization.RunAsync(
        sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<FlowOSUser>>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.LegacyPhoneNumberNormalization"),
        CancellationToken.None);

    // #5795 — the same fixup as #5405 above, for crm.clients.phone: an already-present but
    // non-canonical value (Contact.PhoneNumber, unlike AccountPhoneKey, cannot add a missing country
    // code on write, so nothing else ever revisits one). Idempotent and conservative the same way.
    await FlowOS.Web.CRM.CrmClientPhoneNormalization.RunAsync(
        sp.GetRequiredService<CrmDbContext>(),
        sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Tenancy.ITenantContextAccessor>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.CRM.CrmClientPhoneNormalization"),
        CancellationToken.None);

    // #8286 step 2b — the origin of the clients that predate `crm.clients.origin`, by facts only (a booking, a purchase), once: a mark in crm.backfill_runs stops the second start. The numbers are logged
    // and kept in the mark's summary.
    await FlowOS.Web.CRM.ClientOriginBackfillJob.RunAsync(
        sp.GetRequiredService<CrmDbContext>(),
        sp.GetRequiredService<BookingDbContext>(),
        sp.GetRequiredService<FlowOS.Modules.Memberships.Infrastructure.Persistence.MembershipsDbContext>(),
        sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Tenancy.ITenantContextAccessor>(),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.CRM.ClientOriginBackfillJob"),
        CancellationToken.None);

    // #11044 — a linked client whose record holds no phone gets the account's CONFIRMED one, once (a mark in crm.backfill_runs stops the second start). The Identity read stays here, in the
    // composition root; from now on Client.SyncAccountPhone keeps it current on every booking.
    await FlowOS.Web.CRM.ClientAccountPhoneBackfillJob.RunAsync(
        sp.GetRequiredService<CrmDbContext>(),
        async (accountIds, ct) => await sp.GetRequiredService<Microsoft.AspNetCore.Identity.UserManager<FlowOSUser>>().Users
            .Where(u => accountIds.Contains(u.Id) && u.PhoneNumberConfirmed && u.PhoneNumber != null && u.PhoneNumber != string.Empty)
            .ToDictionaryAsync(u => u.Id, u => u.PhoneNumber!, ct),
        sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Tenancy.ITenantContextAccessor>(),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.CRM.ClientAccountPhoneBackfillJob"),
        CancellationToken.None);

    // Dev convenience only — never seed a Host in staging/production.
    if (isLocalEnvironment)
        await DevAdminSeeder.SeedHostAsync(sp, builder.Configuration);

    // Scenario seeding (FLOWOS_SEED_PROFILE). No-op when unset; hard-guards Production.
    await sp.GetRequiredService<FlowOS.Web.Seeding.SeedRunner>().RunAsync(
        app.Environment.EnvironmentName,
        Environment.GetEnvironmentVariable("FLOWOS_SEED_PROFILE"),
        sp,
        CancellationToken.None);

    // #3185 — Pro cutover: grandfather every studio already using Shop/Gamification into a time-boxed Pro
    // trial so none is locked out now that those surfaces are Pro-gated. Idempotent (skips subjects that
    // already have a subscription), so it is safe to run on every boot and no-ops once the cutover is done.
    // After seeding so a locally-seeded studio is grandfathered too; in staging/production seeding is a no-op.
    await ProCutoverGrandfatherBackfill.RunAsync(
        sp.GetRequiredService<GamificationDbContext>(),
        sp.GetRequiredService<FlowOS.Modules.Platform.Application.Subscriptions.GrandfatherProTrialHandler>(),
        sp.GetRequiredService<TimeProvider>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.ProCutoverGrandfatherBackfill"));

    // #4018 — DisciplineMastery backfill: credits every sealed occurrence that predates
    // OccurrenceSealedMasteryHandler (#4008). Idempotent (the DB unique index on (ActorId, OccurrenceRef)
    // refuses a re-credit), safe to leave running on every boot until the cutover is well past — same
    // shape as ProCutoverGrandfatherBackfill above.
    await FlowOS.Web.Practitioner.DisciplineMasteryBackfill.RunAsync(
        sp.GetRequiredService<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>(),
        sp.GetRequiredService<FlowOS.Modules.Practitioner.Application.Commands.RecordDisciplineMasteryIncrementHandler>());

    // #10291 / DEC-404 — the attended-visit history: every class sealed before the live consumer (#7398) gets its visits, mapped as the
    // live path maps them, with no reward and no achievement for a past threshold. Idempotent (a class with a visit is skipped), safe on
    // every boot — same shape as the DisciplineMastery backfill above.
    await FlowOS.Web.Gamification.AttendedVisitsHistoryBackfill.RunAsync(
        sp.GetRequiredService<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>(),
        sp.GetRequiredService<FlowOS.Modules.Gamification.Application.Queries.IAttendedVisitRepository>(),
        sp.GetRequiredService<FlowOS.Web.Gamification.AttendedVisitsReconciler>(),
        sp.GetRequiredService<FlowOS.Modules.Gamification.Application.Commands.RecordAttendedVisitHistoryHandler>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Gamification.AttendedVisitsHistoryBackfill"));

    // #4629 — personal-data projection backfill: the projection (#4618) is built from outbox rows, and
    // the outbox landed 12 July 2026, so every aggregate that has not changed since then is invisible
    // to an export. Idempotent per instance (checked against what is already projected, not against a
    // run marker), safe to leave running on every boot until every actor is caught up — same shape as
    // the two backfills above.
    await FlowOS.Web.Privacy.PersonalDataProjectionBackfillJob.RunAsync(
        sp.GetRequiredService<FlowOS.BuildingBlocks.Infrastructure.Outbox.OutboxDbContext>(),
        sp.GetRequiredService<CrmDbContext>(),
        sp.GetRequiredService<BookingDbContext>(),
        sp.GetRequiredService<AttendanceDbContext>(),
        sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Tenancy.ITenantContextAccessor>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Privacy.PersonalDataProjectionBackfillJob"));

    // #4644 — client-kind reclassification: the PaymentClientIdKind migration cannot read crm.clients (a
    // Payments migration reaching into another module's schema), so every existing
    // orders/payments/stored_payment_methods row is provisionally 'PlatformActor'. Reclassifies to
    // 'CrmClient' where the row's client_id actually names a CRM client in the same tenant — legitimate
    // here, in the Web composition root, the way it was not in the migration. Idempotent by construction
    // (WHERE client_kind = 'PlatformActor' excludes an already-reclassified row), safe on every boot.
    await FlowOS.Web.Payments.ClientKindClassificationBackfillJob.RunAsync(
        sp.GetRequiredService<PaymentsDbContext>(),
        sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Payments.ClientKindClassificationBackfillJob"));

    // DEC-377 / #8294 — the person · occurrence read model: an exact rebuild from the outbox log, or only its check. OFF unless asked
    // for, by setting Scheduling:OccurrenceRelations:Rebuild to "check" (replays inside a transaction that is rolled back and logs
    // the drift) or "rebuild" (commits when no handler failed). The first fill after a deploy is "rebuild"; set it back afterwards.
    // flowos-ops#2731 — a check or a rebuild that throws is logged and the app starts: an unhandled exception here ended the process on
    // every start, and the container restarted into the same crash while the deploy's health wait gave up on it.
    try
    {
        await FlowOS.Web.Scheduling.OccurrenceRelationRebuildJob.RunAsync(
            builder.Configuration["Scheduling:OccurrenceRelations:Rebuild"],
            sp.GetRequiredService<FlowOS.Web.Scheduling.OccurrenceRelationRebuilder>(),
            sp.GetRequiredService<ILoggerFactory>().CreateLogger("FlowOS.Web.Scheduling.OccurrenceRelationRebuildJob"));
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        app.Logger.LogError(ex, "Occurrence relations: the start-up check/rebuild failed; the app starts without it");
    }
}

// #9975, DEC-139 item 7 — seed the hiding projection by replaying the outbox log. OUTSIDE the applyMigrations block for the same reason as the platform-administrator grant below: that switch is
// false on a restart outside the deploy path, and «the projection was never seeded» is exactly the state that empties the public catalogue. A failure is logged and leaves it not ready (fail
// closed, visible in the «hiding-projections» health check); the next start tries again.
{
    await using var hidingScope = app.Services.CreateAsyncScope();
    try
    {
        // #10012 — an account locked before the lock drove the hiding layer is mirrored first, so its SubjectHidingChanged is in the log the seeding replays.
        await hidingScope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Identity.AccountLockHidingBackfill>().RunAsync(CancellationToken.None);
        await hidingScope.ServiceProvider.GetRequiredService<FlowOS.Web.Hiding.HidingProjectionSeeder>().SeedAsync(CancellationToken.None);
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Hiding projections could not be seeded; the public reads that use them stay empty until they are (DEC-139 item 8)");
    }
}

// Platform administrators (#3567) — OUTSIDE the applyMigrations block, for the same reason as the
// legal-document seed below and the one the review of this PR caught: `applyMigrations` defaults to
// FALSE in staging and production (the daemon's deploy path forces it true, nothing else does), so
// inside the block this would silently skip on any restart or recreate outside that path — and
// flowos-ops#300 is the recorded instance of that toggle drifting to false on the VPS. "The platform
// has no reachable administrator" is not a state to arrive at by way of a migration flag.
// Grants only, never revokes; no-ops when Platform:Admins is unset.
{
    await using var adminScope = app.Services.CreateAsyncScope();
    await PlatformAdminSeeder.SeedAsync(adminScope.ServiceProvider, builder.Configuration);
}

// «Синтез» production provisioning (#4328) — OUTSIDE the applyMigrations block, for the same reason as
// the platform-administrator grant above: `applyMigrations` defaults to FALSE in staging and production,
// so inside the block this would silently skip on any restart or recreate outside the daemon's deploy
// path. No-ops unless FLOWOS_PROVISION_SYNTEZ is explicitly on, and it is idempotent, so the flag can be
// left on for exactly one deploy and taken away again. Deliberately NOT routed through SeedRunner: that
// runner throws in Production and the guard is correct — this writes one real studio, not synthetic data.
{
    await using var syntezScope = app.Services.CreateAsyncScope();
    try
    {
        await FlowOS.Web.Studios.SyntezProductionProvisioner.RunAsync(syntezScope.ServiceProvider, CancellationToken.None);
    }
    catch (Exception ex)
    {
        // NEVER takes the site down, exactly like the legal-document seed below. The flag stays set until
        // a separate owner action removes it, so every restart in that window re-runs the whole sequence —
        // one transient database or media failure would otherwise become a crash-loop on flowos.in.ua, and
        // an unprovisioned studio is a far smaller failure than an unreachable platform. Logged at Error so
        // it is visible in Loki; the studio is verified by its EFFECT (/s/syntez, /practitioners), never by
        // the absence of this line.
        syntezScope.ServiceProvider.GetRequiredService<ILoggerFactory>()
            .CreateLogger("SyntezProductionProvisioner")
            .LogError(ex, "Syntez provisioning failed; the platform started without it.");
    }
}

// Legal documents (#3540) — deliberately OUTSIDE the applyMigrations block. An environment that
// applies its migrations by some other route would otherwise serve a consent line linking to a policy
// that was never seeded: the sentence would look remediated while the document stayed unreadable,
// which is the original defect wearing a fix. Never throws — a failure here degrades /privacy to its
// "not available yet" state rather than stopping the application.
{
    await using var legalScope = app.Services.CreateAsyncScope();
    await FlowOS.Web.Legal.LegalDocumentSeeder.SeedAsync(legalScope.ServiceProvider);
}

// #3345 — must be the FIRST middleware: everything after it (auth challenges, redirects, absolute
// URL generation, the `secure` cookie decision) reads Request.Scheme, and this is what makes that
// scheme reflect the browser's https rather than the tunnel's plain http hop.
app.UseForwardedHeaders();

// DEC-412 — `/en/…` is the application under a path base. The prefix has to move before routing chooses the endpoint, and an explicit UseRouting is what
// stops the host from adding its own ahead of this middleware; everything after it sees the endpoint as before.
app.UseMiddleware<FlowOS.Web.Localization.PublicLanguageMiddleware>();
app.UseRouting();

// #9987 (a DAST finding, #9892) — every deployed environment is served over https and reached only through the tunnel (web is published on
// 127.0.0.1 alone), yet measured on staging the app answers a request that says X-Forwarded-Proto: https with an antiforgery cookie that is NOT
// Secure, i.e. it still believes the request is plain http, while the same build honours the header on a developer machine. Until that is
// understood the scheme is stated rather than inferred: in Production, Staging and Demo a request IS https. The Secure
// attribute then follows from what is true, and the antiforgery service (which refuses a Secure cookie on a request it thinks is not
// SSL) has no request to refuse.
if (FlowOS.Web.Security.SecureCookiePolicy.IsServedOverHttps(app.Environment))
{
    app.Use((context, next) =>
    {
        context.Request.Scheme = Uri.UriSchemeHttps;
        return next(context);
    });
}

// #4380 — PublicSurfaceExistenceMiddleware below can write its localized 404 body and short-circuit
// the pipeline before the full-precedence UseFlowOsRequestLocalization() below (after UseAuthentication)
// ever runs, so its IStringLocalizer<PublicResource> always resolved against the default culture rather
// than the visitor's. This early pass resolves culture from the same options before that middleware runs;
// only the cookie provider can apply here (no user is authenticated yet), which is exactly what an
// anonymous public-surface visitor has. The later pass re-resolves with full precedence (user claim first)
// for every other request, so an authenticated user's culture setting is unaffected. Scoped to the three
// route prefixes PublicSurfaceExistenceMiddleware governs (same shape as the UseWhen below), so every
// other request — static files, authenticated pages — pays for one RequestLocalizationMiddleware pass,
// not two.
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/s")
            || context.Request.Path.StartsWithSegments("/p")
            || context.Request.Path.StartsWithSegments("/pages")
            || context.Request.Path.StartsWithSegments("/help"),
    branch => branch.UseFlowOsRequestLocalization());

// #3719 — resolves whether a public storefront/profile/content-page slug exists BEFORE the request
// reaches Blazor's router, so Response.StatusCode is set while the response has not started at all.
// Must run before the status-code-pages branch below, which decides what a non-2xx status becomes.
app.UseMiddleware<PublicSurfaceExistenceMiddleware>();

// HTML error-page redirects are for page navigation; /media serves assets and must return raw
// status codes (404/403/401) so an <img> fails cleanly rather than following a redirect.
//
// #2971 — /api is the same case and was simply never added, because until the Mini App there was no
// caller to notice. A JSON client that gets 401 was instead handed 302 → /error/401 → 200 text/html,
// so `fetch(...).ok` came back TRUE for a rejected login and the failure only surfaced later, as a
// JSON parse error. An API that reports "unauthorized" as "200 OK" is lying to every client it has.
//
// #3719 — /s, /p, /pages are excluded too: PublicSurfaceExistenceMiddleware above already set the
// correct 404 for these before Blazor rendered its own (already correct) not-found body, and a redirect
// to /error/404 here would both discard that body AND put an anonymous storefront visitor on the
// admin-shell 404 (a «До стрічки» link to a feed they have no account to see).
// TRC-ICAL-FEED-001 (#4405) — /feeds is the same case as /media and /api above: a calendar client
// reads the status line, not an HTML body, and ical-feed-blueprint.md's 404/503 contract is meaningless
// once this redirect rewrites either into a 302 -> /error/{0} -> 200 text/html.
// #4619 — /privacy/export is /media's case exactly: it serves an archive, and its 404 is a SECURITY
// answer. The endpoint renders an expired link, an exhausted one, a wrong token and an unknown package
// as one flat 404 on purpose, so that none of them can be told apart; rewriting that into
// 302 -> /error/404 -> 200 text/html would replace the one thing every refusal has in common with a
// redirect to the admin shell — which an anonymous person following a link from their mail client has
// no account to see (#3719's objection, arriving on a different route).
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/media")
            && !context.Request.Path.StartsWithSegments("/api")
            && !context.Request.Path.StartsWithSegments("/feeds")
            && !context.Request.Path.StartsWithSegments("/privacy/export")
            && !context.Request.Path.StartsWithSegments("/s")
            && !context.Request.Path.StartsWithSegments("/p")
            && !context.Request.Path.StartsWithSegments("/pages")
            // #5375 — Meta reads the handshake's STATUS CODE. Rewriting a 403 into a 302 to an HTML
            // error page still fails the handshake, but it makes "refused" indistinguishable from
            // "the app redirected somewhere" in Meta's dashboard and in our own probes.
            && !context.Request.Path.StartsWithSegments("/messenger/webhook")
            // Z3 (#10375) — Zoom reads the STATUS CODE of its endpoint validation and of every delivery; a 401 (bad signature), 400 or 503 rewritten into a 302 to an HTML page would read
            // as «the app redirected somewhere» in Zoom's dashboard, not as the refusal it is.
            && !context.Request.Path.StartsWithSegments("/webhooks/zoom"),
    branch =>
    {
        branch.UseStatusCodePagesWithRedirects("/error/{0}");

        // #9973 — an unknown route answered 302 -> /error/404 -> 200, a soft 404 a crawler indexes. This one is
        // registered AFTER the redirect above, so it sits inside it and sees a 404 first: it answers in place
        // with the public not-found body, and the redirect (which only acts on a response with no body yet)
        // then has nothing left to do. Every other status falls through to the redirect, unchanged.
        branch.UseStatusCodePages(async status =>
        {
            var http = status.HttpContext;
            if (http.Response.StatusCode == StatusCodes.Status404NotFound)
                await PublicNotFoundResponse.WriteAsync(
                    http, http.RequestServices.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<PublicResource>>());
        });
    });
app.UseMiddleware<SecurityHeadersMiddleware>();

// #2971 — serve the Telegram Mini App's directory URL as its index.html. A bot's Web App URL is
// configured once, by hand, and naturally ends in a slash (…/telegram-miniapp/?t=<tenant>); without
// this it falls through to the 404 redirect and the Mini App simply never opens. Scoped to this one
// prefix on purpose: a global UseDefaultFiles would start serving an index.html from every directory
// under wwwroot, which is a routing change nobody asked for.
app.UseDefaultFiles(new DefaultFilesOptions
{
    RequestPath = "/telegram-miniapp",
    FileProvider = new PhysicalFileProvider(
        Path.Combine(app.Environment.WebRootPath, "telegram-miniapp"))
});

// #7251, ADR-0024 §8 — the booking widget's loader is pasted into studios' own sites under a URL that
// never changes within a major version, so it carries a SHORT cache lifetime: a fix reaches every site
// within minutes, with nobody re-pasting anything. Every other static file keeps the default behaviour.
// #9384 — the two scripts linked by a plain path revalidate instead of living out the edge's default lifetime; see UnversionedScripts.
app.Use(async (context, next) =>
{
    if (FlowOS.Web.Caching.UnversionedScripts.Matches(context.Request.Path))
    {
        context.Response.OnStarting(() =>
        {
            if (!context.Response.Headers.ContainsKey(Microsoft.Net.Http.Headers.HeaderNames.CacheControl))
                context.Response.Headers.CacheControl = "no-cache";
            return Task.CompletedTask;
        });
    }

    await next();
});
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (context.Context.Request.Path.StartsWithSegments("/embed/v1"))
            context.Context.Response.Headers.CacheControl = "public, max-age=300";
    },
});
app.UseMiddleware<CorrelationIdMiddleware>();
// #7529 — labels a 500 for /error/500 (the code, the page to retry); see the class.
app.UseMiddleware<ServerErrorReferenceMiddleware>();
// #8432 — an exception nobody handled becomes a logged 500 here, so the redirect to /error/500 follows. Inside the
// labelling above (it sees the 500), outside DomainProblemDetails (domain errors keep their own answer).
app.UseMiddleware<UnhandledExceptionMiddleware>();
app.UseMiddleware<DomainProblemDetailsMiddleware>();
app.UseMiddleware<FlowOS.Web.Account.OperatorLockedSignInMiddleware>();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
// Runs after authentication so context.User is populated; redirects suspended/deactivated tenants
// to /account/tenant-unavailable instead of returning a raw 403 to the browser.
app.UseMiddleware<TenantSuspensionMiddleware>();
app.UseAuthorization();
// After authentication AND authorization: an authenticated read is keyed by the tenant claim (TenantReadCachePolicy), and a cache ahead of either
// would serve one tenant's answer to another caller or to an anonymous one.
app.UseOutputCache();
// After authentication so the user-setting culture provider can read the signed-in user's claim;
// provider chain then falls through to cookie → Accept-Language → default (epic #942, #1014).
app.UseFlowOsRequestLocalization();
app.UseAntiforgery();
app.UseMiddleware<TenantIdEnricherMiddleware>();

app.MapAccountEndpoints();
app.MapVerificationStandEndpoints();
FlowOS.Web.Embed.BookingDoorEndpoints.MapBookingDoorEndpoints(app);
app.MapPasskeyEndpoints();
app.MapPhoneOtpEndpoints();
app.MapTelegramSignIn();
app.MapGet(FlowOS.Web.Telegram.TelegramOidcSignIn.CallbackPath, (
        HttpContext ctx,
        FlowOS.Web.Telegram.TelegramOidcSignIn oidc,
        IHttpClientFactory http,
        FlowOS.Web.Telegram.ITelegramKeyAccounts keyAccounts,
        FlowOS.Modules.Telegram.Application.Ports.IPlatformTelegramBindingRepository bindings,
        FlowOS.Web.Telegram.ITelegramSignInRegistration registration,
        Microsoft.AspNetCore.Identity.UserManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser> userManager,
        Microsoft.AspNetCore.Identity.SignInManager<FlowOS.Modules.Platform.Domain.Identity.FlowOSUser> signInManager,
        FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate releaseFlags,
        ILogger<FlowOS.Web.Telegram.TelegramOidcSignIn> logger,
        CancellationToken ct) =>
    oidc.CallbackAsync(ctx, http, keyAccounts, bindings, registration, userManager, signInManager, releaseFlags, logger, ct)).AllowAnonymous(); // #12209
app.MapMetaDataDeletionEndpoints();
app.MapMetaDeauthorizeEndpoints();
app.MapConversionEndpoints();
app.MapPublicApiEndpoints();
app.MapConsentEndpoints();
app.MapFeedbackEndpoints();
app.MapInvitationEndpoints();
app.MapBookingReturnEndpoints();
app.MapCultureEndpoints();
app.MapUiPreferenceEndpoints();
app.MapTenantIntegrationAdminEndpoints();
app.MapIntegrationsGoogleConnectEndpoints();
app.MapIntegrationsGoogleBusinessConnectEndpoints();
app.MapTenantAdminEndpoints();
app.MapPlaceCharacteristicsEndpoints();
app.MapGeoSuggestionEndpoints();
app.MapNearbyStudiosEndpoints();
app.MapScheduleEndpoints();
app.MapPushEndpoints();
app.MapBookingEndpoints();
app.MapPublicBookingEndpoints();
app.MapPublicBookingPhoneOtpEndpoints();
app.MapPublicBookingGuestRegisterEndpoints();
app.MapMarketingConsentWithdrawalEndpoints();
app.MapPublicVenuelessGuestRegisterEndpoints();
app.MapVenuelessBookingEndpoints();
app.MapClientEndpoints();
// #5787 — GET /attendance/{bookingId} (AttendanceEndpoints.cs) removed: AttendanceRecord.Create lost
// its last production caller in #5767, so the endpoint could only ever answer NotFound. Confirmed
// unused across the whole repo — see AttendanceAdminClient.GetByBookingAsync's own removal.
app.MapNotificationEndpoints();
app.MapMembershipEndpoints();
app.MapPaymentEndpoints();
FlowOS.Web.Payments.PaymentReceiptEndpoints.MapPaymentReceiptEndpoints(app);
app.MapPlatformBillingEndpoints();
// Gamification (achievements + points/leaderboard/rewards) is free for every studio (#6960): it was a Pro
// capability under #3182 until the owner lifted the gate. Each endpoint carries its own authorization.
app.MapGamificationPointsEndpoints();
app.MapShopEndpoints();
app.MapGdprEndpoints();
app.MapDataExportDownloadEndpoints();
app.MapPractitionerEndpoints();
app.MapPractitionerDiscoveryEndpoints();
app.MapPlatformMediaOrphanEndpoints();
app.MapTrustLedgerEndpoints();
app.MapExportSignatureVerificationEndpoints();
app.MapCollaborationEndpoints();
app.MapPractitionerScheduleEndpoints();
app.MapPractitionerGoogleCalendarConnectEndpoints();
app.MapZoomConnectEndpoints();
app.MapZoomWebhookEndpoints();
app.MapSitemapEndpoints();
app.MapIcalFeedEndpoints();
app.MapIcalSlotEndpoints();
FlowOS.Web.Presentation.QrEndpoints.MapQrEndpoints(app);
app.MapRobotsTxtEndpoint();
app.MapSocialCardEndpoints();
app.MapLlmsTxtEndpoint();
FlowOS.Web.ClassCatalogue.ClassCatalogueEndpoints.MapClassCatalogueEndpoints(app);
FlowOS.Web.SEO.IndexNow.IndexNowKeyEndpoints.MapIndexNowKeyEndpoint(app);
app.MapTelegramWebhookEndpoints();
app.MapPlatformTelegramWebhookEndpoints();
app.MapMessengerWebhookEndpoints();
app.MapTelegramMiniAppEndpoints();
app.MapTelegramMiniAppReadEndpoints();
app.MapTelegramAdminEndpoints();
app.MapMessengerPageConnectEndpoints();
app.MapMetaBusinessConnectEndpoints();
app.MapPractitionerInstagramConnectEndpoints();
app.MapContentAdminEndpoints();
app.MapPublicContentEndpoints();
app.MapMediaEndpoints();

app.MapHealthChecks("/health/live", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Live });
app.MapHealthChecks("/health/ready", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Ready });
app.MapHealthChecks("/health/deep", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Deep });
app.MapHealthChecks("/health/migrations", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Migrations, ResponseWriter = FlowOS.Web.Observability.HealthCheckFilters.WriteMigrationsResponseAsync });
app.MapBadgeEndpoints();
app.MapCircuitTelemetryEndpoints();
app.MapRazorComponents<App>()
    // #9986 (a DAST finding, #9892) — the second Content-Security-Policy header on every page was this: Blazor adds `Content-Security-Policy: frame-ancestors 'self'`
    // to its own endpoints by default. SecurityHeadersMiddleware already states the app's policy, including `frame-ancestors` — 'none' everywhere, the studio's own
    // declared origins on the booking widget's framed page (ADR-0024). Two policies INTERSECT, so Blazor's 'self' would have beaten a studio's list: a widget on
    // the studio's own site is not 'self'. One policy, in one place, is what the middleware is for; Blazor's is switched off.
    .AddInteractiveServerRenderMode(options => options.ContentSecurityFrameAncestorsPolicy = null);

app.Run();
