// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Scheduling.Infrastructure;

public static class SchedulingInfrastructureExtensions
{
    public static IServiceCollection AddSchedulingInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Scheduling")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Scheduling' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<SchedulingDbContext>(options => options
            .UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        services.AddScoped<IScheduleSlotRepository, ScheduleSlotRepository>();
        services.AddScoped<ISpaceLedClassReader, SpaceLedClassReader>();
        // #9975, DEC-139 — this module's local projection of hidden actors: one class answers both the write (the handler) and the read (the public schedules).
        services.AddScoped<EfHiddenActorProjection>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.IHiddenActorProjection>(sp => sp.GetRequiredService<EfHiddenActorProjection>());
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors>(sp => sp.GetRequiredService<EfHiddenActorProjection>());
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ApplySubjectHidingChangedHandler>();
        // #7347 — the alarm sweep reads the classes in an alarm across tenants; the same scoped repository answers both.
        services.AddScoped<IAlarmedSlotReader>(sp => (ScheduleSlotRepository)sp.GetRequiredService<IScheduleSlotRepository>());
        services.AddScoped<IAlarmWindowSlotReader>(sp => (ScheduleSlotRepository)sp.GetRequiredService<IScheduleSlotRepository>());
        services.AddScoped<ISlotHostingRequestRepository, SlotHostingRequestRepository>();
        services.AddScoped<ISubstitutionRequestRepository, SubstitutionRequestRepository>();
        services.AddScoped<IScheduleSlotTitleLookup, ScheduleSlotTitleLookup>();
        services.AddScoped<ISlotOriginReader, SlotOriginReader>();
        services.AddScoped<IOwnedUpcomingClassReader, OwnedUpcomingClassReader>();
        services.AddScoped<ITenantTaughtDisciplinesReader, TenantTaughtDisciplinesReader>();
        services.AddScoped<IScheduleSlotStartLookup, ScheduleSlotStartLookup>();
        services.AddScoped<IScheduleSlotEndLookup, ScheduleSlotEndLookup>();
        services.AddScoped<ISlotHostingRequestTitleLookup, SlotHostingRequestTitleLookup>();
        services.AddScoped<IStudioInstructorRepository, StudioInstructorRepository>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceTeacherWriteBasis, FlowOS.Modules.Scheduling.Application.Queries.SpaceTeacherLeadsBasis>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceTeamMembers, FlowOS.Modules.Scheduling.Application.Queries.SpaceTeamRosterMembers>();
        services.AddScoped<FlowOS.BuildingBlocks.Application.Platform.ISpaceWriteCandidates, FlowOS.Modules.Scheduling.Application.Queries.SpaceTeacherRosterCandidates>();
        services.AddScoped<IHallRepository, HallRepository>();
        services.AddScoped<IHallNameLookup, HallNameLookup>();
        services.AddScoped<IPractitionerAvailabilityRepository, PractitionerAvailabilityRepository>();
        services.AddScoped<ILeasedHostGrantRepository, LeasedHostGrantRepository>();
        services.AddScoped<IPersonOccurrenceRelationRepository, PersonOccurrenceRelationRepository>();
        services.AddScoped<OccurrenceRelationHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.PlatformAdmin.GetStudioClassIdsInWindowForOperatorHandler>();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.PlatformAdmin.GetStudioOnlineClassesWeekForOperatorHandler>();
        services.AddScoped<CreateScheduleSlotHandler>();
        services.AddScoped<CreateScheduleSlotDraftHandler>();
        services.AddScoped<CreateSlotSeriesDraftHandler>();
        services.AddScoped<SendSlotHostingRequestHandler>();
        services.AddScoped<SendSlotHostingRequestFromDraftHandler>();
        services.AddScoped<ConfirmSlotHostingRequestHandler>();
        services.AddScoped<DeclineSlotHostingRequestHandler>();
        services.AddScoped<GetHostingRequestForStudioHandler>();
        services.AddScoped<GetMyHostingRequestsHandler>();
        services.AddScoped<GetOwnHostingRequestDraftHandler>();
        services.AddScoped<ReviseHostingRequestDraftHandler>();
        services.AddScoped<CancelSlotHostingRequestHandler>();
        services.AddScoped<ExpireDueSlotHostingRequestsHandler>();
        services.AddScoped<ReplaceLeaderHandler>();
        services.AddScoped<ReportLeaderCannotComeHandler>();
        services.AddScoped<GetSubstitutionOptionsHandler>();
        services.AddScoped<RequestSubstitutionHandler>();
        services.AddScoped<AcceptSubstitutionHandler>();
        services.AddScoped<DeclineSubstitutionHandler>();
        services.AddScoped<CancelSubstitutionHandler>();
        services.AddScoped<CloseSubstitutionsForCancelledClassHandler>();
        services.AddScoped<ExpireDueSubstitutionRequestsHandler>();
        services.AddScoped<SetSlotMeetingLinkHandler>();
        services.AddScoped<CreateHistoricalScheduleSlotHandler>();
        services.AddScoped<CreateSlotSeriesHandler>();
        services.AddScoped<OpenSlotForBookingHandler>();
        services.AddScoped<CancelSlotHandler>();
        services.AddScoped<PauseSlotHandler>();
        services.AddScoped<EnterSlotAlarmHandler>();
        services.AddScoped<ApplyMinBookingsRuleHandler>();
        services.AddScoped<MoveAlarmedSlotHandler>();
        services.AddScoped<ChooseNewTimeHandler>();
        services.AddScoped<SuggestNewTimeHandler>();
        services.AddScoped<EndSlotAlarmHandler>();
        services.AddScoped<ResumeSlotHandler>();
        services.AddScoped<UpdateScheduleSlotHandler>();
        services.AddScoped<UpdateScheduleSlotSeriesHandler>();
        services.AddScoped<ParseScheduleImportHandler>();
        services.AddScoped<ParseScheduleIcsHandler>();
        services.AddScoped<ConfirmScheduleImportHandler>();
        services.AddScoped<ConfirmScheduleImportAsDraftsHandler>();
        services.AddScoped<GetSlotForEditHandler>();
        services.AddScoped<GetSlotHostDetailHandler>();
        services.AddScoped<GetStudioInstructorsHandler>();
        services.AddScoped<CreateStudioInstructorHandler>();
        services.AddScoped<DeleteStudioInstructorHandler>();
        services.AddScoped<UpdateStudioInstructorHandler>();
        services.AddScoped<ArchiveStudioInstructorHandler>();
        services.AddScoped<AnonymiseStudioInstructorHandler>();
        services.AddScoped<SetStudioInstructorShowOnPublicPageHandler>();
        services.AddScoped<ReplaceInstructorOnFutureClassesHandler>();
        services.AddScoped<GetStudioLeadersHandler>();
        services.AddScoped<LinkInstructorActorHandler>();
        services.AddScoped<GetTenantScheduleQueryHandler>();
        services.AddScoped<GetSlotsByIdsQueryHandler>();
        services.AddScoped<GetTenantSlotsInWindowQueryHandler>();
        services.AddScoped<GetTeacherSlotsInWindowQueryHandler>();
        services.AddScoped<GetLeaderClassesQueryHandler>();
        services.AddScoped<GetLeasedSlotsInWindowQueryHandler>();
        services.AddScoped<GetAvailableSlotsHandler>();
        services.AddScoped<GetPublicClassCalendarHandler>();
        services.AddScoped<GetCalendarProjectionHandler>();
        services.AddScoped<GetPractitionerCalendarHandler>();
        services.AddScoped<GetClassAvailabilityQueryHandler>();
        services.AddScoped<GetStudentFeedHandler>();
        services.AddScoped<GetTeacherFeedHandler>();
        services.AddScoped<GetHostFeedHandler>();
        services.AddScoped<GetTeacherCommitmentsHandler>();
        services.AddScoped<GetHostCommitmentsHandler>();
        services.AddScoped<GetEventDetailHandler>();
        services.AddScoped<IsActorSlotInstructorHandler>();
        services.AddScoped<GetPublicOpenSlotsHandler>();
        services.AddScoped<ISlotOfferReader, Persistence.EfSlotOfferReader>();
        services.AddScoped<GetHallsHandler>();
        services.AddScoped<GetHallOccupancyHandler>();
        services.AddScoped<GetHallBusyIntervalsHandler>();
        services.AddScoped<MoveSlotOnlineHandler>();
        services.AddScoped<SetSlotPlaceHandler>();
        services.AddScoped<GetOnlineWeekQuotaHandler>();
        services.AddScoped<PlaceDraftInLeasedHallHandler>();
        services.AddScoped<DiscardOwnDraftHandler>();
        services.AddScoped<DeleteDraftSlotHandler>();
        services.AddScoped<GetHostCalendarHandler>();
        services.AddScoped<CreateHallHandler>();
        services.AddScoped<UpdateHallHandler>();
        services.AddScoped<DeleteHallHandler>();
        services.AddScoped<ClaimSlotHandler>();
        services.AddScoped<GetUnclaimedOpenSlotsHandler>();
        services.AddScoped<SetSlotIncludeInPublicFeedHandler>();
        services.AddScoped<GetPublishedSessionsForFeedHandler>();
        services.AddScoped<UpdateAvailabilityBlocksHandler>();

        services.AddScoped<IEmptinessProbe, PractitionerAvailabilityEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PersonOccurrenceRelationEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, LeasedHostGrantEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, StudioInstructorEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, SlotHostingRequestEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, SubstitutionRequestEmptinessProbe>();

        return services;
    }
}
