// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Feeds;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.AirAlarm;
using FlowOS.Modules.Integrations.Application.PowerSchedule;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Infrastructure.GoogleCalendar;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.AirAlarm;
using FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;
using FlowOS.Modules.Integrations.Infrastructure.Registry;
using FlowOS.Modules.Integrations.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Modules.Integrations.Infrastructure;

public static class IntegrationsInfrastructureExtensions
{
    public static IServiceCollection AddIntegrationsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Integrations")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Integrations' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<IntegrationsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<ITenantIntegrationRepository, TenantIntegrationRepository>();
        services.AddScoped<IExternalAccountRepository, ExternalAccountRepository>();
        services.AddScoped<ITenantFeedTokenRepository, TenantFeedTokenRepository>();
        services.TryAddSingleton<IFeedTokenGenerator, FeedTokenGeneratorAdapter>();
        services.AddScoped<GetTenantFeedTokenByValueHandler>();
        services.AddScoped<IIntegrationEventLogger, EfIntegrationEventLogger>();
        // #6027 — the studio detail's integrations section: a cross-tenant read, reachable only from PlatformAdmin/.
        services.AddScoped<FlowOS.Modules.Integrations.Application.PlatformAdmin.IPlatformAdminIntegrationRepository,
            FlowOS.Modules.Integrations.Infrastructure.PlatformAdmin.PlatformAdminIntegrationRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.PlatformAdmin.ListStudioIntegrationsForOperatorHandler>();
        // #5989 — /platform/integrations' cross-tenant failures section.
        services.AddScoped<FlowOS.Modules.Integrations.Application.PlatformAdmin.ListIntegrationFailuresForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.PlatformAdmin.GetProviderActivityForOperatorHandler>();
        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — no dedicated retry/timeout policy: this adapter
        // is consumed by the outbox drain path, which already retries the whole handler on failure
        // (docs/architecture/integration-guidelines.md "Retry baseline"), so a second retry layer here
        // would double-retry the same transient failure.
        services.AddHttpClient<IGoogleCalendarAdapter, GoogleCalendarAdapter>();
        // #3173 — the code<->token exchange for the tenant (Pattern A) connect flow. Bound to the SAME
        // "GoogleOAuth" config section Practitioner's own GoogleOAuthOptions uses — see that options
        // class's doc comment for why.
        //
        // NAMED typed client, deliberately: AddHttpClient<TClient, TImpl>() with no name computes the
        // registered client's name from TClient's SHORT type name only, ignoring namespace — so this and
        // Practitioner's OWN (differently-namespaced) IGoogleOAuthClient collide the moment both modules'
        // Infrastructure share one DI container, which every composition root (Program.cs, and any
        // WebApplicationFactory-based integration test that boots the whole app) does. Unnamed, this threw
        // "HttpClient factory already has a registered client with the name 'IGoogleOAuthClient'" the
        // instant ANY integration test touching Program.cs ran — found by CI (flowos/ci#662acd41), not
        // locally: no single-project unit/integration test build wires both modules' Infrastructure
        // together, so nothing short of booting the whole app surfaces this.
        services.Configure<GoogleOAuthOptions>(configuration.GetSection("GoogleOAuth"));
        services.AddHttpClient<IGoogleOAuthClient, GoogleOAuthClient>("Integrations.GoogleOAuthClient");
        services.AddScoped<GoogleCalendarTokenRefreshCoordinator>();
        // #10258 (G4) — the space's Google Business Profile: the REST client and the service that reads/points it with one token refresh.
        services.AddHttpClient<FlowOS.Modules.Integrations.Application.GoogleBusinessProfile.IGoogleBusinessProfileClient, FlowOS.Modules.Integrations.Infrastructure.GoogleBusinessProfile.GoogleBusinessProfileClient>("Integrations.GoogleBusinessProfileClient");
        services.AddScoped<FlowOS.Modules.Integrations.Application.GoogleBusinessProfile.GoogleBusinessProfileService>();
        // #3026/#3173 — resolves the deferred durability question: EF-backed (IntegrationsDbContext),
        // scoped per-request like every other repository here. Replaces InMemoryOAuthStateStore, which
        // survived neither a restart mid-flow nor a second replica answering the callback.
        services.AddScoped<IOAuthStateStore, PersistedOAuthStateStore>();
        services.AddSingleton<IIntegrationFeatureFlags, StaticIntegrationFeatureFlags>();
        services.AddSingleton<IProviderCapabilityRegistry, ProviderCapabilityRegistry>();
        services.AddSingleton<ITenantContextAccessor, ScopedTenantContextAccessor>();
        var dpKeyPath = configuration["DataProtection:KeyPath"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "flowos", "dp-keys");

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeyPath))
            .SetApplicationName("FlowOS");
        services.AddScoped<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();
        // Zoom Z1 (#10373, DEC-410): a person's own Zoom connection and the meeting made for a class. Named typed
        // client for the same reason as the Google one above.
        services.AddScoped<FlowOS.Modules.Integrations.Application.Security.IPersonCredentialEncryptionService, DataProtectionPersonCredentialEncryptionService>();
        services.Configure<FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomOptions>(configuration.GetSection("Zoom"));
        services.AddHttpClient<FlowOS.Modules.Integrations.Application.Zoom.IZoomApiClient, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomApiClient>("Integrations.ZoomApiClient");
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.IZoomConnectionRepository, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomConnectionRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.IZoomMeetingRequestRepository, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomMeetingRequestRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.ZoomAccessTokenProvider>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.ConnectZoomHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.DisconnectZoomHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.GetZoomConnectionHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.CreateZoomMeetingHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.DeleteZoomMeetingHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.IZoomParticipantEventRepository, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomParticipantEventRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.ReceiveZoomParticipantEventHandler>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IEmptinessProbe, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomParticipantEventEmptinessProbe>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.Zoom.EraseZoomDataHandler>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IEmptinessProbe, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomConnectionEmptinessProbe>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IEmptinessProbe, FlowOS.Modules.Integrations.Infrastructure.Zoom.ZoomMeetingRequestEmptinessProbe>();
        services.AddScoped<TenantIntegrationAdminStatusQueryHandler>();
        services.AddScoped<DisableTenantIntegrationHandler>();
        services.AddScoped<EnableTenantFeedTokenHandler>();
        services.AddScoped<RegenerateTenantFeedTokenHandler>();
        services.AddScoped<DisableTenantFeedTokenHandler>();
        services.AddScoped<GetTenantFeedTokenForActorHandler>();
        services.AddScoped<ActivateTenantCalendarSyncHandler>();
        services.AddScoped<DeactivateTenantCalendarSyncHandler>();
        services.AddScoped<ITenantCalendarSyncRecordRepository, TenantCalendarSyncRecordRepository>();
        services.AddScoped<SyncSessionToCalendarHandler>();
        services.AddScoped<RemoveSessionFromCalendarHandler>();
        services.AddScoped<UpdateSessionCalendarEventHandler>();

        // #3173 — registered WITH their caller in the same change (IntegrationsGoogleConnectEndpoints,
        // src/Web), per the rule the #3026 comment this replaces spent nine paragraphs establishing:
        // OrphanedHandlerGuardTests (#2559) exists precisely to stop a handler being registered before it
        // has one. DisconnectExternalProviderHandler is NOT here — deleted rather than wired; see
        // ExternalAccount.Disconnect's own doc comment for the recorded reason.
        services.AddScoped<ConnectExternalProviderHandler>();
        services.AddScoped<RefreshExternalTokenHandler>();
        services.AddScoped<ProbeGoogleIntegrationHealthHandler>();
        services.AddScoped<EnsureTenantFlowOsCalendarHandler>();

        // #10379 / DEC-409 — the power-outage schedules: one platform poll of the open data, kept in memory, read by a rule that shows nothing
        // when the day or the operator's stamp is not right. Behind Release.Integrations.PowerSchedule (the worker checks it every tick).
        services.Configure<OutageDataUaOptions>(configuration.GetSection(OutageDataUaOptions.SectionName));
        services.AddHttpClient(PowerSchedulePoller.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IPowerScheduleSnapshots, InMemoryPowerScheduleSnapshots>();
        services.TryAddSingleton<PowerOutageWindowReader>();
        services.TryAddSingleton<PowerSchedulePoller>();
        services.AddHeartbeatWorker<PowerScheduleSyncWorker>(
            "integrations-power-schedule-sync",
            sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<OutageDataUaOptions>>().Value.PollInterval);

        // #10378 / DEC-409 — the real air-alarm source: one platform poll of the ACTIVE adapter, reconciled into the held region state, which raises
        // RegionAlarmChanged through the outbox. Behind Release.Integrations.AirAlarmSource (the poller checks it every tick).
        services.Configure<AirAlarmOptions>(configuration.GetSection(AirAlarmOptions.SectionName));
        services.AddHttpClient(AlertsInUaSource.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<IAlarmSignalSource, AlertsInUaSource>();
        services.AddScoped<IAlarmSignalStore, EfAlarmSignalStore>();
        services.AddScoped<IAlarmStateReader, EfAlarmStateReader>();
        services.AddScoped<AnnounceSpaceAlarmHandler>();
        services.AddScoped<EndSpaceAlarmHandler>();
        services.AddSingleton<IAlarmSourceHealth, InMemoryAlarmSourceHealth>();
        // #13976 — Meta conversions of a space or a teacher.
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.IAdsConversionConnectionRepository, FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdsConversionConnectionRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.EraseTeacherAdsConversionsHandler>();
        services.Configure<FlowOS.Modules.Integrations.Infrastructure.AdsConversions.MetaConversionsOptions>(configuration.GetSection("MetaConversions"));
        services.AddHttpClient<FlowOS.Modules.Integrations.Application.AdsConversions.IMetaConversionsApi, FlowOS.Modules.Integrations.Infrastructure.AdsConversions.MetaConversionsApiClient>("Integrations.MetaConversionsApiClient", http => http.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.AdsConversionTokenGate>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.GetSpaceAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.GetTeacherAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.ConnectSpaceAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.ConnectTeacherAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.DisconnectSpaceAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.DisconnectTeacherAdsConversionsHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.IAdClickPermissionRepository, FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdClickPermissionRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.AllowAdClickHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.RefuseAdClickHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.IPendingAdsConversionRepository, FlowOS.Modules.Integrations.Infrastructure.AdsConversions.PendingAdsConversionRepository>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.RecordAdsConversionHandler>();
        services.AddScoped<FlowOS.Modules.Integrations.Application.AdsConversions.SendPendingAdsConversionsHandler>();
        services.AddHeartbeatWorker<FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdsConversionSenderWorker>(
            "integrations-ads-conversion-sender",
            FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdsConversionSenderWorker.SweepInterval);
        services.AddHeartbeatWorker<FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdClickPermissionRetentionWorker>(
            "integrations-ad-click-permission-retention",
            FlowOS.Modules.Integrations.Infrastructure.AdsConversions.AdClickPermissionRetentionWorker.SweepInterval);
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IEmptinessProbe, FlowOS.Modules.Integrations.Infrastructure.AdsConversions.TeacherAdsConversionConnectionEmptinessProbe>();

        services.AddScoped<ISpaceAlarmSourceRepository, EfSpaceAlarmSourceRepository>();
        services.AddScoped<GetSpaceAlarmSourceHandler>();
        services.AddScoped<SetSpaceAlarmSourceHandler>();
        services.AddScoped<AlarmSignalReconciler>();
        services.TryAddSingleton<AirAlarmPoller>();
        services.AddHeartbeatWorker<AirAlarmPollWorker>(
            "integrations-air-alarm-poll",
            sp => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<AirAlarmOptions>>().Value.PollInterval);

        return services;
    }
}
