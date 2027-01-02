// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Privacy;
using FlowOS.Web.Privacy;
using Microsoft.AspNetCore.HttpOverrides;
using FlowOS.Media;
using FlowOS.Web.Observability;
using FlowOS.Web.Security;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Gamification.Application.Ports;
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.BuildingBlocks.Infrastructure.Analytics;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.BuildingBlocks.Infrastructure.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Signing;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection.Extensions;
using FlowOS.Web.Adapters;
using FlowOS.Web.Admin;
using FlowOS.Web.Attendance;
using FlowOS.Web.Booking;
using FlowOS.Web.Geo;
using FlowOS.Web.CRM;
using FlowOS.Web.Memberships;
using FlowOS.Web.Shop;
using FlowOS.Web.Payments;
using FlowOS.Web.Notifications;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Localization;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Practitioner;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.Web.Telegram;
using FlowOS.Web.Feeds;
using FlowOS.Modules.Telegram.Application.MiniApp;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Messenger.Infrastructure;
using FlowOS.Modules.Conversations.Infrastructure;
using FlowOS.Modules.Leasing.Infrastructure;
using FlowOS.Web.Messenger;
using FlowOS.Web.Account;
using Microsoft.EntityFrameworkCore;
using Radzen;

namespace FlowOS.Web;

/// <summary>Registrations that belong to no module: options, HTTP clients, authentication, the host's own services. Several methods because they are called between the module registrations whose order they share a service type with (#11377).</summary>
public static class HostWebExtensions
{
    public static IServiceCollection AddHostWebPart1(this IServiceCollection services, IConfiguration configuration)
    {
        // #5421 — AddPlatformInfrastructure registers the social providers; this decides what the person sees
        // when one of them refuses the token exchange. Without it the refusal is an unhandled exception.
        services.AddSocialAuthRemoteFailureHandling();

        return services;
    }

    public static IServiceCollection AddHostWebPart2(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ConsentClient>();

        services.AddSingleton<IDeveloperConsoleClient, DeveloperConsoleClient>();

        services.AddSingleton<FlowOS.Web.DeveloperPlatform.IStudioAppsClient, FlowOS.Web.DeveloperPlatform.StudioAppsClient>();

        services.AddOptions<PublicApiRateLimitOptions>().BindConfiguration(PublicApiRateLimitOptions.SectionName);

        services.AddSingleton<PublicApiLimits>();
        services.AddOptions<FlowOS.Web.FirstParty.AndroidAppLinkOptions>().BindConfiguration(FlowOS.Web.FirstParty.AndroidAppLinkOptions.SectionName);
        services.AddOptions<FlowOS.Web.FirstParty.FirstPartyRateLimitOptions>().BindConfiguration(FlowOS.Web.FirstParty.FirstPartyRateLimitOptions.SectionName);
        services.AddSingleton<FlowOS.Web.FirstParty.FirstPartyLimits>();

        services.AddWebhookEventHandlers();

        services.AddTelegramModule(configuration);

        services.AddMessengerModule(configuration);

        services.AddLeasingModule(configuration);

        services.AddConversationsModule(configuration);

        services.AddScoped<ITelegramSchedulePort, TelegramScheduleAdapter>();

        services.AddScoped<ITelegramBookingPort, TelegramBookingAdapter>();

        services.AddScoped<IJwtTokenService, TelegramJwtService>();

        services.AddScoped<IssueTelegramMiniAppTokenHandler>();
        // A report about FlowOS, from the web's form and from the app (#13942).
        services.AddScoped<FlowOS.Web.Public.FeedbackIntake>();

        return services;
    }

    public static IServiceCollection AddHostWebPart3(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMediaCapability(configuration);

        return services;
    }

    public static IServiceCollection AddHostWebPart4(this IServiceCollection services, IConfiguration configuration)
    {
        // #4871 — the «Синтез» reference studio's PII (host name, address, telephone, biography, price list)
        // moved out of tracked source into config. No ValidateOnStart, unlike Pricing above: this section is read
        // only by the opt-in `reference-syntez` seed scenario and by SyntezProductionProvisioner behind its own
        // env-var gate, so an ordinary deployment that runs neither must not fail to boot over it. Each read site
        // throws its own loud, specific error (ReferenceTenantOptions.Required) if invoked unconfigured.
        services.AddOptions<FlowOS.Web.Studios.ReferenceTenantOptions>()
            .Bind(configuration.GetSection(FlowOS.Web.Studios.ReferenceTenantOptions.SectionName));

        // #3537 — address suggestions are fetched by US now, not by the browser, so the geocoder call needs a
        // server-side HttpClient. A named/typed client rather than `new HttpClient()`: connection reuse matters
        // for an endpoint hit several times per typed address, and a hard timeout matters more — a geocoder that
        // hangs must not hold a request thread while a studio owner waits for a menu that is only an accelerator.
        services.AddSingleton<GeoSuggestionCache>();

        return services;
    }

    public static IServiceCollection AddHostWebPart5(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpClient<PhotonGeoSuggestionProvider>(client =>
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
        services.AddHttpClient<FlowOS.Web.Geo.OsmTileProvider>(client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("FlowOS/1.0 (+https://github.com/DMykhalchenko/FlowOS)");
        });

        // #4518 — probes the Maps Embed API server-side so a refused key degrades to "no map" instead of
        // Google's own error box reaching a public visitor. Singleton: the verdict is cached in-process, keyed
        // by nothing (one platform-wide key), so a scoped/transient client would just re-probe every request.
        services.AddHttpClient(FlowOS.Web.Maps.GoogleMapsEmbedKeyProbe.HttpClientName, client =>
        {
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        services.AddSingleton<FlowOS.Web.Maps.IGoogleMapsEmbedKeyProbe, FlowOS.Web.Maps.GoogleMapsEmbedKeyProbe>();

        services.AddScoped<IAchievementUnlockPort, AchievementUnlockAdapter>();

        services.AddScoped<IPointsAwardPort, PointsAwardAdapter>();

        return services;
    }

    public static IServiceCollection AddHostWebPart6(this IServiceCollection services, IConfiguration configuration)
    {
        // Cross-module adapters — live in the web host, the only layer that may reference both modules.
        services.AddScoped<IMembershipValidationPort, MembershipValidationAdapter>();

        return services;
    }

    public static IServiceCollection AddHostWebPart7(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IMembershipConsumePort, MembershipConsumeAdapter>();

        // #3120 — consumption at seal. Both seal handlers take this as a REQUIRED dependency, so losing this
        // line makes them unresolvable: sealing fails visibly rather than succeeding while charging nobody.
        // Outside Development that surfaces at the first seal, not at startup (ValidateOnBuild defaults on
        // only in Development) — fail-closed, but at first use.
        services.AddScoped<ISealedVisitConsumptionPort, SealedVisitConsumptionAdapter>();

        services.AddScoped<TeacherVisitRedemption>();

        return services;
    }

    public static IServiceCollection AddHostWebPart8(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddTenantIntegrationAdminAuthorization();

        services.AddFlowOsLocalization();

        services.AddRazorComponents()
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

        services.AddMemoryCache();
        // #11840 — the platform-wide public reads: concurrent requests on an expired entry share one read.
        services.AddHybridCache();

        services.AddSingleton<FlowOS.Web.Circuits.SuspendedCircuitHubFilter>();

        services.AddCascadingAuthenticationState();

        services.AddAuthorization(FlowOSAuthorizationPolicies.Configure);

        return services;
    }

    public static IServiceCollection AddHostWebPart9(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.Access.ISpaceAccessClient, FlowOS.Web.Access.SpaceAccessClient>();

        services.AddScoped<ISuspendedSpaceClient, SuspendedSpaceClient>();

        services.AddScoped<IClientPermissionCheck, ClientPermissionCheck>();

        services.AddScoped<IPlatformAdminGate, PlatformAdminGate>();

        services.AddScoped<IPlatformRoleGate, PlatformRoleGate>();

        // #5977 — a revoked operator's cookie must stop working on the NEXT request, not after Identity's default
        // 30-minute revalidation interval: revoking a platform role updates the security stamp, and this is what makes
        // the cookie validator compare it on every request.
        services.Configure<Microsoft.AspNetCore.Identity.SecurityStampValidatorOptions>(
            options => options.ValidationInterval = TimeSpan.Zero);

        services.AddRadzenComponents();

        services.AddScoped<IWaitlistClient, WaitlistClient>();

        services.AddScoped<FlowOS.Web.Drafts.IDraftStore, FlowOS.Web.Drafts.DraftStore>();

        services.AddScoped<FlowOS.Web.Offline.IOfflineSnapshotStore, FlowOS.Web.Offline.OfflineSnapshotStore>();

        services.AddScoped<IOnlineJoinClient, OnlineJoinClient>();

        services.AddScoped<IRescheduleClient, RescheduleClient>();

        services.AddScoped<ICrmAdminClient, CrmAdminClient>();

        services.AddScoped<IClientVisitsClient, ClientVisitsClient>();

        services.AddScoped<IClientCardFactsClient, ClientCardFactsClient>();

        services.AddScoped<IClientNoteAccess, ClientNoteAccess>();

        services.AddScoped<IClientMembershipsClient, ClientMembershipsClient>();

        services.AddScoped<IClientAwaitingPaymentClient, ClientAwaitingPaymentClient>();

        services.AddScoped<IScheduleAdminClient, ScheduleAdminClient>();

        services.AddScoped<ISlotPlaceClient, SlotPlaceClient>();

        services.AddScoped<IStudioInstructorClient, StudioInstructorClient>();

        services.AddScoped<ILeaderCardClient, LeaderCardClient>();

        services.AddScoped<IPublicScheduleClient, PublicScheduleClient>();

        services.AddScoped<IStudioPublicHomeClient, StudioPublicHomeClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart10(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IStudentBookingClient, StudentBookingClient>();
        services.AddScoped<IInstallPromptSignals, InstallPromptSignals>();
        services.AddScoped<FlowOS.Web.Shell.IShellAccountReader, FlowOS.Web.Shell.ShellAccountReader>();
        services.AddScoped<FlowOS.Web.Shell.IPersonPrincipalReader, FlowOS.Web.Shell.PersonPrincipalReader>();
        services.AddScoped<FlowOS.Web.Shell.IPersonFactsReader, FlowOS.Web.Shell.PersonFactsReader>();
        services.AddScoped<FlowOS.Web.Settings.IMySettingsClient, FlowOS.Web.Settings.MySettingsClient>();
        services.AddScoped<FlowOS.Web.Settings.IMySecurityClient, FlowOS.Web.Settings.MySecurityClient>();
        services.AddScoped<FlowOS.Web.Shell.IShellUnreadClient, FlowOS.Web.Shell.ShellUnreadClient>();
        services.AddScoped<FlowOS.Web.Shell.IShellBillingSignals, FlowOS.Web.Shell.ShellBillingSignals>();
        services.AddScoped<FlowOS.Web.Shell.IShellHostSettings, FlowOS.Web.Shell.ShellHostSettings>();

        return services;
    }

    public static IServiceCollection AddHostWebPart11(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IStudentWaitlistClient, StudentWaitlistClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart12(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<WaitlistSeatOfferer>();

        services.AddScoped<IBookingAdminClient, BookingAdminClient>();

        services.AddScoped<IMembershipAdminClient, MembershipAdminClient>();

        services.AddScoped<IMembershipUsageClient, MembershipUsageClient>();

        services.AddScoped<IMembershipSaleClient, MembershipSaleClient>();

        // #3741 — the storefront membership-purchase surface (/s/{Slug}/buy/{PlanId}). Composes Platform, Memberships,
        // CRM and Payments for one page; every operation runs in its own child scope (ADR-0014).
        services.AddScoped<IMembershipPurchaseClient, MembershipPurchaseClient>();
        services.AddScoped<IPlanOfferClient, PlanOfferClient>();

        // #11551 — /gift/{Code}: the activation of a gift and the brake on its anonymous lookup.
        services.AddScoped<IGiftRedemptionClient, GiftRedemptionClient>();

        services.AddSingleton<GiftLinkRateLimiter>();
        // #13667 — /m/{Code}: joining a shared membership by its link.
        services.AddScoped<IMembershipInviteClient, MembershipInviteClient>();

        services.AddScoped<IPaymentAdminClient, PaymentAdminClient>();

        services.AddScoped<IStudentPaymentMethodsClient, StudentPaymentMethodsClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart13(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPractitionerClient, PractitionerClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart14(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.LearningPaths.IPlanSeriesClient, FlowOS.Web.LearningPaths.PlanSeriesClient>();

        services.AddScoped<FlowOS.Web.LearningPaths.IPlanStartClient, FlowOS.Web.LearningPaths.PlanStartClient>();
        services.AddScoped<FlowOS.Web.LearningPaths.ILearningPlanOffersClient, FlowOS.Web.LearningPaths.LearningPlanOffersClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart15(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPractitionerDisciplineDetailClient>(sp => (PractitionerClient)sp.GetRequiredService<IPractitionerClient>());

        services.AddScoped<ITeacherActivationClient, TeacherActivationClient>();

        services.AddScoped<IPractitionerBookingPolicyClient, PractitionerBookingPolicyClient>();

        services.AddScoped<IDiscoverClient, DiscoverClient>();

        services.AddScoped<ITrustLedgerClient, TrustLedgerClient>();

        services.AddScoped<FlowOS.Web.People.IPeopleClient, FlowOS.Web.People.PeopleClient>();

        services.AddScoped<FlowOS.Web.People.IMyTeachersClient, FlowOS.Web.People.MyTeachersClient>();
        services.AddScoped<FlowOS.Web.Student.IMyDisciplinesClient, FlowOS.Web.Student.MyDisciplinesClient>();
        services.AddScoped<FlowOS.Web.People.IMyTeachersPageReader, FlowOS.Web.People.MyTeachersPageReader>();
        services.AddScoped<FlowOS.Web.Public.IDirectoryReader, FlowOS.Web.Public.DirectoryReader>();
        services.AddScoped<FlowOS.Web.Public.PublicSpaceGate>();
        services.AddScoped<FlowOS.Web.Public.ISpacePageReader, FlowOS.Web.Public.SpacePageReader>();
        services.AddScoped<FlowOS.Web.Scheduling.ISpaceRequestSender, FlowOS.Web.Scheduling.SpaceRequestSender>();
        services.AddScoped<FlowOS.Web.Public.ISpaceClassesReader, FlowOS.Web.Public.SpaceClassesReader>();
        services.AddScoped<FlowOS.Web.Public.IContentPageReader, FlowOS.Web.Public.ContentPageReader>();
        services.AddScoped<FlowOS.Web.Public.TeacherPageReader>();
        services.AddScoped<FlowOS.Web.Public.ITeacherPageReader>(sp => sp.GetRequiredService<FlowOS.Web.Public.TeacherPageReader>());

        services.AddScoped<ICollaborationClient, CollaborationClient>();

        services.AddScoped<IInstructorInvitationClient, InstructorInvitationClient>();

        services.AddScoped<IPractitionerScheduleClient, PractitionerScheduleClient>();

        services.AddScoped<IAttendanceAdminClient, AttendanceAdminClient>();

        services.AddOptions<FlowOS.Web.Pricing.PricingCatalogueOptions>()
            .Bind(configuration.GetSection(FlowOS.Web.Pricing.PricingCatalogueOptions.SectionName))
            .ValidateOnStart();

        services.AddSingleton<
            Microsoft.Extensions.Options.IValidateOptions<FlowOS.Web.Pricing.PricingCatalogueOptions>,
            FlowOS.Web.Pricing.PricingCatalogueOptionsValidator>();

        services.AddScoped<INotificationsAdminClient, NotificationsAdminClient>();
        services.AddScoped<IEventSoundQuietHours, EventSoundQuietHours>();

        services.AddScoped<IHiddenBannerClient, HiddenBannerClient>();
        services.AddScoped<FlowOS.Web.Booking.IAfterBookingClient, FlowOS.Web.Booking.AfterBookingClient>();
        services.AddScoped<ICountdownClient, CountdownClient>();

        services.AddScoped<IPersonalNotificationsClient, PersonalNotificationsClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart16(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<NotificationReadSignal>();
        services.AddScoped<FlowOS.Web.Shell.ShellAccountSignal>();

        return services;
    }

    public static IServiceCollection AddHostWebPart17(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IContentAdminClient, ContentAdminClient>();

        services.AddScoped<IPublicContentClient, PublicContentClient>();

        services.AddScoped<IPlatformContentAdminClient, PlatformContentAdminClient>();

        services.AddScoped<IPublicPlatformContentClient, PublicPlatformContentClient>();

        services.AddScoped<IPublicLegalDocumentClient, PublicLegalDocumentClient>();

        services.AddScoped<ILegalDocumentAdminClient, LegalDocumentAdminClient>();

        services.AddScoped<IShopAdminClient, ShopAdminClient>();

        services.AddScoped<FlowOS.Web.Presentation.IPosterClient, FlowOS.Web.Presentation.PosterClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart18(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<IPublicShopClient, PublicShopClient>();
        services.AddScoped<IPublicShopOrderClient, PublicShopOrderClient>();
        services.AddScoped<ISpaceShopReader, SpaceShopReader>();

        services.AddScoped<ITelegramAdminClient, TelegramAdminClient>();

        services.AddScoped<IPublicCalendarFeedClient, PublicCalendarFeedClient>();

        services.AddScoped<IPractitionerGoogleCalendarClient, PractitionerGoogleCalendarClient>();

        services.AddScoped<IStudioSettingsClient, StudioSettingsClient>();

        services.AddScoped<FlowOS.Web.Settings.ISpaceSettingsFactsClient, FlowOS.Web.Settings.SpaceSettingsFactsClient>();
        services.AddScoped<FlowOS.Web.Settings.ITeacherSettingsFactsClient, FlowOS.Web.Settings.TeacherSettingsFactsClient>();

        services.AddScoped<FlowOS.Web.Overview.ISpaceOverviewClient, FlowOS.Web.Overview.SpaceOverviewClient>();

        services.AddScoped<FlowOS.Web.Overview.ITeacherOverviewClient, FlowOS.Web.Overview.TeacherOverviewClient>();

        services.AddScoped<IHostingRequestClient, HostingRequestClient>();

        services.AddScoped<ISubstitutionClient, SubstitutionClient>();

        services.AddScoped<IPremisesClient, PremisesClient>();

        services.AddScoped<FlowOS.Web.Studios.HostProvisioning>();

        // #5242 — LearningPaths clients, scope-isolated (ADR-0014); their surface callers land in #4900's C3/C5/C6.
        services.AddScoped<ILearningPathClient, LearningPathClient>();
        services.AddScoped<IPlanStepsReader>(sp => sp.GetRequiredService<ILearningPathClient>());

        // #6305 — the owner-scoped lesson source for the editor's picker and AddStepAsync's DEC-146 rule-3 guard.
        services.AddScoped<ILearningPathStepContent, LearningPathStepContent>();

        services.AddScoped<IEnrollmentClient, EnrollmentClient>();

        services.AddScoped<IIntegrationsAdminClient, IntegrationsAdminClient>();

        services.AddScoped<FlowOS.Web.Integrations.ISpaceAlarmSourceClient, FlowOS.Web.Integrations.SpaceAlarmSourceClient>();

        // #10258 (G4) — the space's Google Business Profile: preview, import into the space page, booking link. Scope-isolated per operation (ADR-0014).
        services.AddScoped<IGoogleBusinessImportClient, GoogleBusinessImportClient>();

        services.AddScoped<IPaymentProviderConnectionsClient, PaymentProviderConnectionsClient>();

        // net11 task 1.3 (#11827): what a page may ask of the request and of the client, answered by one scoped object that App.razor attaches the request to.
        services.AddScoped<FlowOS.Web.PlatformServices.HttpRequestContext>();
        services.AddScoped<FlowOS.Web.PlatformServices.IRequestContext>(sp => sp.GetRequiredService<FlowOS.Web.PlatformServices.HttpRequestContext>());
        services.AddScoped<FlowOS.Web.PlatformServices.IClientStorage>(sp => sp.GetRequiredService<FlowOS.Web.PlatformServices.HttpRequestContext>());
        services.AddScoped<FlowOS.Web.PlatformServices.IThemePreference, FlowOS.Web.PlatformServices.CookieThemePreference>();

        // net11 task 1.4 (#11828): the three things a page used to ask of the JS runtime itself — a shell answers each natively.
        services.AddScoped<FlowOS.Web.PlatformServices.IAttributionReader, FlowOS.Web.Account.AttributionInterop>();
        services.AddScoped<FlowOS.Web.PlatformServices.IViewportProbe, FlowOS.Web.Components.JsViewportProbe>();

        services.AddScoped<ITenantPaymentSettingsClient, TenantPaymentSettingsClient>();

        services.AddScoped<IPractitionerPaymentRulesClient, PractitionerPaymentRulesClient>();

        return services;
    }

    public static IServiceCollection AddHostWebPart19(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<FlowOS.Web.WhatsNew.IChangelogSource>(
            new FlowOS.Web.WhatsNew.EmbeddedChangelogSource(typeof(Program).Assembly));

        // #9893 (D52-H3) — the help centre: articles embedded from docs/help/articles, pictures + marker rectangles from the capture run's manifest in wwwroot.
        // An article that names a release flag (`flag:`) is published only where the flag is on; an unknown name publishes nothing.
        services.AddSingleton<FlowOS.Web.Help.IHelpCatalogue>(sp =>
        {
            var gate = sp.GetRequiredService<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
            return new FlowOS.Web.Help.EmbeddedHelpCatalogue(typeof(Program).Assembly,
                name => FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.All.FirstOrDefault(f => f.Name == name) is { } flag && gate.IsEnabled(flag));
        });

        services.AddSingleton<FlowOS.Web.Guides.IGuideCatalogue>(sp => new FlowOS.Web.Guides.EmbeddedGuideCatalogue(typeof(Program).Assembly, sp.GetService<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>()));

        services.AddScoped<FlowOS.Web.Help.HelpSheetState>();

        // #13702 (D52-K25) — «Чим допомогти?»: what the mark key knows of the person.
        services.AddScoped<FlowOS.Web.Help.IHelpChoiceClient, FlowOS.Web.Help.HelpChoiceClient>();
        services.AddScoped<FlowOS.Web.Help.HelpChoiceState>();

        services.AddSingleton<FlowOS.Web.Help.IHelpShotCatalogue>(sp =>
            new FlowOS.Web.Help.WebRootHelpShotCatalogue(sp.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider));

        // The domain-event outbox (ADR-0015, #2549). One open-generic registration attaches the drain
        // interceptor to EVERY DbContext — including ones that do not exist yet — so an aggregate's events
        // are written in the aggregate's own transaction and can no longer be silently discarded.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<FlowOS.Web.Media.IMediaReferenceScanner, FlowOS.Web.Media.PostgresMediaReferenceScanner>();
        services.AddScoped<FlowOS.Web.Media.PublicPagePhotoRepublisher>();

        services.AddScoped<FlowOS.Web.Media.PlatformMediaOrphanSweep>();

        services.AddSingleton<DomainEventOutboxInterceptor>();

        // #6980 — release-flag read path: default-off toggles that keep unfinished user-visible behaviour dark.
        services.AddReleaseFlags();

        // #4361 (DEC-089) — platform export-signing infrastructure (keypair custody/rotation/verify).
        services.AddPlatformSigning(configuration);

        services.AddScoped(typeof(IDbContextOptionsConfiguration<>), typeof(OutboxOptionsConfiguration<>));

        // The drain (#2550): reads the log and hands each event to whoever subscribes to it.
        services.AddDbContext<OutboxDbContext>(options => options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(
            configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException("Connection string 'Platform' is required for the outbox drain."))));

        services.AddScoped<OutboxDrainer>();

        // #7839 (D24-A0-9): the drain wakes on a NOTIFY from the outbox insert trigger instead of waiting out its interval; the
        // interval stays as the fallback, so a listener that is down only costs latency.
        services.AddOutboxWake(sp =>
            sp.GetRequiredService<IConfiguration>().GetConnectionString("Platform")
            ?? throw new InvalidOperationException("Connection string 'Platform' is required for the outbox wake listener."));

        // #4618 — the interceptor writes a projected record naming the CLIENT it concerns; this pass attaches
        // it to the account, out of band, because the lookup cannot happen inside the SaveChanges that wrote
        // it. The resolver is the only thing in the system that knows a projected record and a CRM client are
        // the same person, which is why it is registered here and nowhere else.
        services.AddScoped<IPersonalDataSubjectResolver, CrmPersonalDataSubjectResolver>();

        services.AddScoped<PersonalDataActorResolver>();

        services.AddScoped<PersonalDataEraser>();

        return services;
    }

    public static IServiceCollection AddHostWebPart20(this IServiceCollection services, IConfiguration configuration)
    {
        // The analytics projection worker (#4149): rolls up the same log into read models for Grafana
        // (flowos-ops#1176) and, later, the tenant statistics screen. Not an IOutboxEventHandler — it keeps its
        // own cursor over Sequence so a rebuild is a matter of resetting one row, and it covers every event
        // type raised rather than only the ones somebody subscribed to.
        services.AddAnalyticsProjection(
            configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException("Connection string 'Platform' is required for the analytics projection worker."));

        return services;
    }

    public static IServiceCollection AddHostWebPart21(this IServiceCollection services, IConfiguration configuration)
    {
        // #7452 (A3, ADR-0026) — live signals: a data-free «something changed» from an outbox handler to the screens of the
        // person it concerns. One broker for the process, one facade per circuit (so a screen can only listen for its own
        // person), and the circuit handler that re-reads everything after a reconnect and unsubscribes on close.
        services.AddSingleton<FlowOS.Web.LiveSignals.LiveSignalBroker>();

        services.AddSingleton<FlowOS.BuildingBlocks.Application.LiveSignals.ILiveSignals>(sp => sp.GetRequiredService<FlowOS.Web.LiveSignals.LiveSignalBroker>());

        services.AddScoped<FlowOS.Web.LiveSignals.CircuitLiveSignals>();

        return services;
    }

    public static IServiceCollection AddHostWebPart22(this IServiceCollection services, IConfiguration configuration)
    {
        // Shared by both host-facing booking handlers so the recipient chain cannot drift between them (#3871).
        services.AddScoped<BookingHostRecipientResolver>();

        // #3893 — shared by all three host-facing handlers: which channels can actually reach the recipient. A
        // channel the host never connected used to get a request row that could only fail, three retries deep,
        // on every notification — measured 4-of-4 on staging.
        services.AddScoped<HostChannelReachability>();

        // D52-X25/X26 (#11364) — the push request for the host-side matters, asked of PushEventCatalog.
        services.AddScoped<HostPushRequester>();

        services.AddScoped<SessionInterestEmailFallbackSweeper>();

        // #6777 — CollaborationRecommended had ZERO consumers: the person a recommendation is addressed to heard nothing, and
        // there is deliberately no inbox. InApp on the event to the practitioner or to every host of the studio; Email is the
        // delayed fallback for a card nobody opened while the recommendation is still Open (the session-interest shape).
        services.AddScoped<CollaborationRecommendationAddressingResolver>();

        services.AddScoped<CollaborationRecommendationEmailFallbackSweeper>();

        // #3782 — same four events, registered after them for the same reason: a best-effort over-settled alert
        // must never sit ahead of the money/receipt handlers above.
        services.AddScoped<OverSettledOrderActionItemWriter>();

        services.AddScoped<FlowOS.Web.Legal.ILegalVersionAnnouncedRecipientResolver, FlowOS.Web.Legal.LegalVersionAnnouncedRecipientResolver>();

        services.AddScoped<FlowOS.Web.Crm.MergedDuplicateBookingResolver>();

        // #4439 — the retry/backoff scheduler #4412 explicitly left out of scope: a Failed
        // TenantCalendarSyncRecord below MaxAttempts otherwise only moves again if its session's outbox event
        // happens to be redelivered, which is not guaranteed on any schedule.
        services.AddScoped<FlowOS.Web.Integrations.CalendarSyncRetryJob>();

        // Zoom Z1 (#10373, DEC-410): the Zoom room of an online class and the person's Zoom connection; one operation, one child scope (ADR-0014).
        services.AddScoped<FlowOS.Web.Integrations.IZoomClient, FlowOS.Web.Integrations.ZoomClient>();
        services.AddScoped<FlowOS.Web.Integrations.IAdsConversionsClient, FlowOS.Web.Integrations.AdsConversionsClient>();
        services.AddScoped<FlowOS.Web.Integrations.AdVisit>();
        services.AddScoped<FlowOS.Web.Integrations.AdPrivacyDoor>();
        services.AddScoped<FlowOS.Web.Integrations.IAdPrivacyClient, FlowOS.Web.Integrations.AdPrivacyClient>();
        services.AddScoped<FlowOS.Web.Integrations.IAdPermissionsClient, FlowOS.Web.Integrations.AdPermissionsClient>();
        services.AddScoped<FlowOS.Web.Integrations.AdConversionRecorder>();
        services.AddScoped<FlowOS.Web.Integrations.IAdConversions, FlowOS.Web.Integrations.AdConversions>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.IAdsConversionFacts, FlowOS.Web.Integrations.AdsConversionFacts>();

        services.AddScoped<FlowOS.Web.WhatsNew.IWhatsNewViewClient, FlowOS.Web.WhatsNew.WhatsNewViewClient>();
        services.AddScoped<FlowOS.Web.WhatsNew.IMyWhatsNewClient, FlowOS.Web.WhatsNew.MyWhatsNewClient>();

        // #7293 — the one origin every absolute public link is built from (configured, else the request's).
        services.AddSingleton<FlowOS.Web.Presentation.IPublicOrigin, FlowOS.Web.Presentation.PublicOriginProvider>();

        services.AddScoped<FlowOS.Web.Errors.IErrorPageIdentityClient, FlowOS.Web.Errors.ErrorPageIdentityClient>();

        // #3708 — the same caller shape as Telegram above, for the Facebook/Instagram delivery row.
        services.AddScoped<IMessengerConnectClient, MessengerConnectClient>();

        services.AddScoped<IPlatformMessengerConnectClient, PlatformMessengerConnectClient>();

        services.AddScoped<IPractitionerInstagramClient, PractitionerInstagramClient>();

        // #3709 — the studio-admin twin: status + disconnect for the tenant's Page connection.
        services.AddScoped<IMessengerAdminClient, MessengerAdminClient>();

        services.AddScoped<FlowOS.Web.Admin.AdminDisciplineGateState>();

        services.AddScoped<IPasswordResetMailer, PasswordResetMailer>();

        services.AddScoped<IPhoneClaimMailer, PhoneClaimMailer>();

        services.AddScoped<IEmailAddCodeMailer, EmailAddCodeMailer>();

        services.AddScoped<IPhoneClaimService, PhoneClaimService>();

        services.AddScoped<IEmailConfirmationMailer, EmailConfirmationMailer>();

        // #5249 — the queue that carries the mail and SMS sends of the anonymous auth doors off the request
        // thread, so a door's response takes the same time whether or not the identifier it was given exists.
        // One object registered three ways on purpose: it IS the queue, it IS the hosted service draining it,
        // and both halves must be the same instance or the doors would enqueue into a channel nobody reads.
        services.AddSingleton<DeferredWorkQueue>();

        services.AddSingleton<IDeferredWork>(sp => sp.GetRequiredService<DeferredWorkQueue>());

        services.AddFlowOsObservability(configuration);

        services.AddFlowOsSecurity(configuration);

        services.AddScoped<FlowOS.Web.Geo.VisitorCityHint>();

        services.AddScoped<FlowOS.Web.Geo.IViewerProfileCityClient, FlowOS.Web.Geo.ViewerProfileCityClient>();
        services.AddScoped<FlowOS.Web.Feed.ICalendarNearbyClient, FlowOS.Web.Feed.CalendarNearbyClient>();

        services.AddOutputCache(options =>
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
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        return services;
    }
}
