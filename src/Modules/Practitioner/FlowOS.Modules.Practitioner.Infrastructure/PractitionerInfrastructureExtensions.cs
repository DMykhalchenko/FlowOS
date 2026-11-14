// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Infrastructure.Feeds;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Feeds;
using FlowOS.Modules.Practitioner.Application.Integrations;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Infrastructure.Integrations;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Practitioner.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Modules.Practitioner.Infrastructure;

public static class PractitionerInfrastructureExtensions
{
    public static IServiceCollection AddPractitionerInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<PractitionerDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IPractitionerProfileRepository, EfPractitionerProfileRepository>();
        // #9975, DEC-139 — this module's local projection of hidden actors: one class answers both the write (the handler) and the read (the public surfaces).
        services.AddScoped<EfHiddenActorProjection>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IHiddenActorProjection>(sp => sp.GetRequiredService<EfHiddenActorProjection>());
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.IPractitionerHiddenActors>(sp => sp.GetRequiredService<EfHiddenActorProjection>());
        services.AddScoped<FlowOS.Modules.Practitioner.Application.Hiding.ApplySubjectHidingChangedHandler>();
        // #5980 — the operator's practitioner directory: platform-owned profiles, read for someone who is not the practitioner.
        services.AddScoped<FlowOS.Modules.Practitioner.Application.PlatformAdmin.IPlatformAdminPractitionerRepository,
            FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin.PlatformAdminPractitionerRepository>();
        services.AddScoped<FlowOS.Modules.Practitioner.Application.PlatformAdmin.ListPractitionersForOperatorHandler>();
        // #5975, action A / DEC-137 §4/§5 — the merge's practitioner-profile-conflict check.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IPractitionerProfileConflictProbe,
            FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin.PractitionerProfileConflictProbe>();
        // #6232 — Relationships asks this before addressing a session-interest request to an actor.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IPractitionerExistenceProbe,
            FlowOS.Modules.Practitioner.Infrastructure.Persistence.PractitionerExistenceProbe>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.IStudioCollaborationProbe,
            FlowOS.Modules.Practitioner.Infrastructure.Persistence.StudioCollaborationProbe>();
        services.AddScoped<ITrustLedgerRepository, EfTrustLedgerRepository>();
        services.AddScoped<IDisciplineMasteryRepository, EfDisciplineMasteryRepository>();
        services.AddScoped<IStudioCollaborationRepository, EfStudioCollaborationRepository>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceTeacherWriteBasis, SpaceTeacherCollaborationBasis>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceTeamMembers, SpaceTeamCollaborationMembers>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceWriteCandidates, SpaceTeacherCollaborationCandidates>();
        services.AddScoped<IInstructorInvitationRepository, EfInstructorInvitationRepository>();
        services.AddScoped<IHostFacetRepository, EfHostFacetRepository>();
        services.AddScoped<IPractitionerFeedTokenRepository, EfPractitionerFeedTokenRepository>();
        services.TryAddSingleton<IFeedTokenGenerator, FeedTokenGeneratorAdapter>();
        services.AddScoped<GetPractitionerFeedTokenByValueHandler>();
        services.AddScoped<IPractitionerIntegrationRepository, EfPractitionerIntegrationRepository>();
        services.AddScoped<IPractitionerCalendarBusyBlockRepository, PractitionerCalendarBusyBlockRepository>();
        services.AddScoped<IPractitionerCalendarSyncRecordRepository, PractitionerCalendarSyncRecordRepository>();
        // DEC-406 (#10259) — the wish for a Google Meet link on a class.
        services.AddScoped<IMeetLinkRequestRepository, MeetLinkRequestRepository>();
        services.AddScoped<IPractitionerCalendarSyncEventPublisher, OutboxPractitionerCalendarSyncEventPublisher>();

        // TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416) — Pattern B's OAuth code->token
        // exchange. One shared FlowOS Google OAuth client (platform-scoped, no per-tenant credential).
        services.Configure<GoogleOAuthOptions>(configuration.GetSection("GoogleOAuth"));
        services.AddHttpClient<IGoogleOAuthClient, GoogleOAuthClient>();

        // Same discipline as the Integrations/Messenger/Payments modules — one DataProtection
        // registration per module's own purpose namespace, so a key compromise in one cannot decrypt
        // another's secrets. Purpose-scoped by PlatformActorId (see DataProtectionCredentialEncryptionService)
        // since PractitionerIntegration is platform-scoped, not tenant-scoped.
        var dpKeyPath = configuration["DataProtection:KeyPath"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "flowos", "dp-keys");
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeyPath))
            .SetApplicationName("FlowOS");
        services.AddScoped<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();

        services.AddScoped<CreatePractitionerProfileHandler>();
        services.AddScoped<ActivateTeacherHandler>();
        services.AddScoped<ActivatePractitionerProfileHandler>();
        services.AddScoped<SuspendPractitionerProfileHandler>();
        services.AddScoped<AddDisciplineHandler>();
        services.AddScoped<GrantDisciplineBaseMasteryHandler>();
        services.AddScoped<RecordDisciplineMasteryIncrementHandler>();
        services.AddScoped<GetDisciplineMasteryHandler>();
        services.AddScoped<RemoveDisciplineHandler>();
        services.AddScoped<SetPractitionerDisciplinesHandler>();
        services.AddScoped<SetPractitionerDisciplineDetailHandler>();
        services.AddScoped<AddOwnDisciplineHandler>();
        services.AddScoped<SetPractitionerAudiencesHandler>();
        services.AddScoped<TakeDownOwnDisciplineHandler>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetPractitionerDisplayNameHandler>();
        services.AddScoped<GetPractitionerProfileHandler>();
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<GetDisciplineTaxonomyHandler>();
        services.AddScoped<SearchPractitionersHandler>();
        services.AddScoped<GetPublicProfileBySlugHandler>();
        services.AddScoped<SetSlugHandler>();
        services.AddScoped<IsSlugAvailableHandler>();
        services.AddScoped<CheckTeacherSlugHandler>();
        services.AddScoped<SetPractitionerLocationHandler>();
        services.AddScoped<SetPractitionerDisplayNameHandler>();
        services.AddScoped<SetPractitionerBioHandler>();
        services.AddScoped<SetPractitionerSocialLinksHandler>();
        services.AddScoped<SetPractitionerPracticeSinceHandler>();
        services.AddScoped<SetPractitionerCancellationWindowHandler>();
        services.AddScoped<SetPractitionerClassDefaultsHandler>();
        services.AddScoped<AddGalleryItemHandler>();
        services.AddScoped<RemoveGalleryItemHandler>();
        services.AddScoped<ReorderGalleryHandler>();
        services.AddScoped<MovePractitionerProfileOnMergeHandler>();

        services.AddSingleton<IDisciplineTaxonomyReader>(_ =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config", "disciplines", "taxonomy.json");
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"Discipline taxonomy not found at '{path}'. Ensure config/disciplines/ ships to the app output directory.");

            return JsonDisciplineTaxonomyReader.FromJson(File.ReadAllText(path));
        });

        // DEC-030 A — load governed weights from versioned JSON under CODEOWNERS (config/trust/),
        // read-only at startup. Resolved lazily; nothing appends in M6 (handler is test-only until M7).
        services.AddSingleton<ITrustWeightConfig>(_ =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config", "trust", "weights.neutral-v1.json");
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"Governed trust weights config not found at '{path}'. Ensure config/trust/ ships to the app output directory.");

            return JsonTrustWeightConfig.FromJson(File.ReadAllText(path));
        });
        services.AddScoped<OpenTrustLedgerHandler>();
        services.AddScoped<AppendActEntryHandler>();
        services.AddScoped<GetTrustLedgerHandler>();
        services.AddScoped<GetTrustLedgerEntriesHandler>();
        services.AddScoped<GetSharedTrustEdgeHandler>();
        services.AddScoped<GetTrustByRoleHandler>();
        // #4619 — the DEC-089 rollup, registered now that it has a caller: DataExportPackageAssembler
        // reads it into the person's own dossier. It was written in #4360 with no caller and no
        // registration, which is a pair worth noticing — a handler nothing resolves cannot fail to
        // resolve, so the missing line was invisible until the day something asked for it.
        services.AddScoped<ExportTrustHistoryHandler>();

        services.AddScoped<ActivateHostFacetForEventHandler>();
        services.AddScoped<RecordHostFacetConfirmationHandler>();

        services.AddScoped<InviteCollaborationHandler>();
        services.AddScoped<InviteInstructorByPhoneHandler>();
        services.AddScoped<GetPendingInstructorInvitationsHandler>();
        services.AddScoped<RevokeInstructorInvitationHandler>();
        services.AddScoped<AcceptInstructorInvitationHandler>();
        services.AddScoped<GetInstructorInvitationPreviewHandler>();
        services.AddScoped<AcceptCollaborationHandler>();
        services.AddScoped<DeclineCollaborationHandler>();
        services.AddScoped<WithdrawCollaborationHandler>();
        services.AddScoped<PauseCollaborationHandler>();
        services.AddScoped<ResumeCollaborationHandler>();
        services.AddScoped<EndCollaborationHandler>();
        services.AddScoped<GrantPorukaHandler>();
        services.AddScoped<GetCollaborationsByActorHandler>();
        services.AddScoped<GetCollaborationsByTenantHandler>();
        services.AddScoped<GetPendingRequestsByTenantHandler>();
        services.AddScoped<GetLiveCollaborationsByTenantHandler>();
        services.AddScoped<GetIsIndependentPractitionerHandler>();

        services.AddScoped<EnablePractitionerFeedTokenHandler>();
        services.AddScoped<RegeneratePractitionerFeedTokenHandler>();
        services.AddScoped<DisablePractitionerFeedTokenHandler>();
        services.AddScoped<GetPractitionerFeedTokenForActorHandler>();
        services.AddScoped<InitiatePractitionerOAuthHandler>();
        services.AddScoped<HandlePractitionerOAuthCallbackHandler>();
        services.AddScoped<RevokePractitionerIntegrationHandler>();
        services.AddScoped<GetPractitionerIntegrationStatusHandler>();
        // #4562 — one resolver shared by all three credential read paths (pull prepare, push prepare,
        // delete prepare), so "is this token still alive, and can it be refreshed?" is answered once.
        services.AddScoped<PractitionerGoogleAccessTokens>();
        services.AddScoped<PreparePractitionerCalendarPullSyncHandler>();
        services.AddScoped<CompletePractitionerCalendarPullSyncHandler>();
        services.AddScoped<GetPractitionerCalendarBusyBlocksHandler>();
        services.AddScoped<PreparePractitionerCalendarSyncHandler>();
        // DEC-406 (#10259) — the wish for a Google Meet link on a class: make it, retry it, prepare and record an attempt.
        services.AddScoped<RequestMeetLinkHandler>();
        services.AddScoped<RetryMeetLinkHandler>();
        services.AddScoped<PrepareMeetLinkHandler>();
        services.AddScoped<IMeetLinkPreparer>(sp => sp.GetRequiredService<PrepareMeetLinkHandler>());
        services.AddScoped<RecordMeetLinkAttemptHandler>();
        services.AddScoped<CompletePractitionerCalendarSyncHandler>();
        services.AddScoped<SetPractitionerFlowOsCalendarHandler>();
        services.AddScoped<PreparePractitionerCalendarDeleteHandler>();
        services.AddScoped<CompletePractitionerCalendarDeleteHandler>();

        services.AddScoped<IEmptinessProbe, PractitionerProfileEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, StudioCollaborationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PractitionerFeedTokenEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, HostFacetActivationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PractitionerCalendarBusyBlockEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, MeetLinkRequestEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PractitionerIntegrationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, DisciplineMasteryEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, MasteryOccurrenceCreditEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TrustLedgerEmptinessProbe>();

        return services;
    }
}
