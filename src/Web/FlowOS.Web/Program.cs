// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Embed;
using FlowOS.Web.Analytics;
using FlowOS.Web.Profile;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Hiding;
using FlowOS.Web.Student;
using FlowOS.Web.Feed;
using FlowOS.Web.Conversations;
using FlowOS.Web.Relationships;
using FlowOS.Web.Seeding;
using FlowOS.Web.Billing;
using FlowOS.Web.Leasing;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.FileProviders;
using FlowOS.Web;
using FlowOS.Web.Media;
using FlowOS.Web.Observability;
using FlowOS.Web.GDPR;
using FlowOS.Web.Security;
using Serilog;
using FlowOS.Modules.Attendance.Infrastructure;
using FlowOS.Modules.Gamification.Infrastructure;
using FlowOS.Modules.Gamification.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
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
using FlowOS.Modules.Platform.Infrastructure;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FlowOS.Modules.Scheduling.Infrastructure;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Admin;
using FlowOS.Web.Badges;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Geo;
using FlowOS.Web.Public;
using FlowOS.Web.CRM;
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
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using FlowOS.Web.Telegram;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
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
builder.Services.AddHostWebPart1(builder.Configuration);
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
builder.Services.AddHostWebPart2(builder.Configuration);
builder.Services.AddSchedulingWeb(builder.Configuration);
builder.Services.AddAccountWeb(builder.Configuration);

builder.Services.AddTelegramWeb(builder.Configuration);

builder.Services.AddWorkersWebPart1(builder.Configuration);

builder.Services.AddNotificationsWeb(builder.Configuration);
builder.Services.AddContentHubInfrastructure(builder.Configuration);
builder.Services.AddLearningPathsInfrastructure(builder.Configuration);
builder.Services.AddHostWebPart3(builder.Configuration);
builder.Services.AddSEOWeb(builder.Configuration);
builder.Services.AddSeedingWeb(builder.Configuration);
builder.Services.AddWorkersWebPart2(builder.Configuration);
builder.Services.AddHostWebPart4(builder.Configuration);

builder.Services.AddComponentsWeb(builder.Configuration);
builder.Services.AddHostWebPart5(builder.Configuration);
builder.Services.AddGamificationWeb(builder.Configuration);
builder.Services.AddHidingWeb(builder.Configuration);
builder.Services.AddOutboxHandlersWeb(builder.Configuration);
builder.Services.AddPlatformWeb(builder.Configuration);

builder.Services.AddHostWebPart6(builder.Configuration);
builder.Services.AddBookingWeb(builder.Configuration);
builder.Services.AddHostWebPart7(builder.Configuration);
builder.Services.AddAttendanceWeb(builder.Configuration);

builder.Services.AddHostWebPart8(builder.Configuration);
builder.Services.AddSecurityWeb(builder.Configuration);
builder.Services.AddHostWebPart9(builder.Configuration);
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
builder.Services.AddClassCatalogueWeb(builder.Configuration);
builder.Services.AddPractitionerWeb(builder.Configuration);
builder.Services.AddHostWebPart10(builder.Configuration);
builder.Services.AddPaymentsWeb(builder.Configuration);
builder.Services.AddHostWebPart11(builder.Configuration);
builder.Services.AddMembershipsWeb(builder.Configuration);
builder.Services.AddHostWebPart12(builder.Configuration);
builder.Services.AddStudentWeb(builder.Configuration);
builder.Services.AddHostWebPart13(builder.Configuration);
builder.Services.AddRelationshipsWeb(builder.Configuration);
builder.Services.AddLeasingWeb(builder.Configuration);
builder.Services.AddHostWebPart14(builder.Configuration);
builder.Services.AddProfileWeb(builder.Configuration);
builder.Services.AddBillingWeb(builder.Configuration);
builder.Services.AddHostWebPart15(builder.Configuration);



builder.Services.AddConversationsWeb(builder.Configuration);
builder.Services.AddHostWebPart16(builder.Configuration);
builder.Services.AddFeedWeb(builder.Configuration);
builder.Services.AddHostWebPart17(builder.Configuration);
builder.Services.AddEmbedWeb(builder.Configuration);
builder.Services.AddHostWebPart18(builder.Configuration);
builder.Services.AddPrivacyWeb(builder.Configuration);
builder.Services.AddHostWebPart19(builder.Configuration);





builder.Services.AddWorkersWebPart3(builder.Configuration);

builder.Services.AddHostWebPart20(builder.Configuration);
builder.Services.AddAnalyticsWeb(builder.Configuration);




builder.Services.AddWorkersWebPart4(builder.Configuration);

builder.Services.AddHostWebPart21(builder.Configuration);
builder.Services.AddCircuitHandlersWeb(builder.Configuration);
builder.Services.AddHostWebPart22(builder.Configuration);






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
