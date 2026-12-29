// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
using FlowOS.Modules.Attendance.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Attendance.Infrastructure;

public static class AttendanceInfrastructureExtensions
{
    public static IServiceCollection AddAttendanceInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Attendance")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Attendance' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<AttendanceDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance")));

        services.AddScoped<IActOccurrenceRepository, ActOccurrenceRepository>();
        services.AddScoped<FlowOS.Modules.Attendance.Application.PlatformAdmin.GetStudiosLastHeldClassForOperatorHandler>();
        services.AddScoped<IActOccurrenceSlotLookup, ActOccurrenceSlotLookup>();
        services.AddScoped<IPresenceProof, MutualConfirmationPresenceProof>();
        services.AddScoped<IEmptinessProbe, AttendanceOccurrenceEmptinessProbe>();
        // #5787 — AttendanceRecordEmptinessProbe (#6064) still reads AttendanceDbContext.AttendanceRecords
        // directly, so the entity + its DbSet mapping stay even though nothing writes to it any more (the
        // last writer, AttendanceRecord.Create's only caller, was removed in #5767). IAttendanceRepository/
        // AttendanceRecordRepository — the write-side abstraction — is gone: GetAttendanceByBookingQuery,
        // its only caller, had zero production callers of its own (confirmed repo-wide) and is gone too.
        // DEC-145 (#6110) closed the disposition question DEC-040 left open: frozen read-only legacy —
        // do not wire a new writer here, and do not delete without first migrating the pre-cutover rows
        // PersonalDataProjectionBackfillJob still reads for GDPR export.
        services.AddScoped<IEmptinessProbe, AttendanceRecordEmptinessProbe>();

        services.AddScoped<OpenActOccurrenceHandler>();
        services.AddScoped<OpenOccurrenceOnScheduleHandler>();
        services.AddScoped<RecordTeacherPresentHandler>();
        services.AddScoped<MoveTeacherPartHandler>();
        services.AddScoped<RecordStudentPresentHandler>();
        services.AddScoped<MarkAllPresentHandler>();
        services.AddScoped<AttachConfirmedWalkInHandler>();
        services.AddScoped<RecordOwnPaymentRequestedHandler>();
        // #3932 — slice c finally landed, so this is registered in the same commit that consumes it (#3096
        // rule). The comment that stood here promised exactly that and was kept by nothing for three weeks:
        // #3241 closed with only its domain slices done, and «прибрати» had no route to a user.
        services.AddScoped<RemoveWalkInPartHandler>();
        // #3088 — self-attested presence + host arbitration.
        services.AddScoped<ConfirmOwnPresenceHandler>();
        services.AddScoped<SelfAttestFromOnlineJoinHandler>();
        services.AddScoped<DeclineOwnPresenceHandler>();
        services.AddScoped<SelfAttestAfterSealHandler>();
        services.AddScoped<JoinBySelfAttestHandler>();
        services.AddScoped<CorroborateWalkInAfterSealHandler>();
        services.AddScoped<HostResolvePresenceHandler>();
        // DEC-390 (#9161) — the corrections of a sealed roster; AttendanceAdminClient is their caller.
        services.AddScoped<RemoveWalkInAfterSealHandler>();
        services.AddScoped<AddWalkInAfterSealHandler>();
        services.AddScoped<CorrectPresenceAfterSealHandler>();
        services.AddScoped<RecordPartNotFulfilledHandler>();
        services.AddScoped<SealActOccurrenceHandler>();
        services.AddScoped<TimeoutSealActOccurrenceHandler>();
        services.AddScoped<HoldOccurrenceForAlarmHandler>();
        services.AddScoped<MarkOccurrenceMovedHandler>();
        services.AddScoped<AbandonOccurrenceHandler>();
        services.AddScoped<ReleaseOccurrenceFromAlarmHandler>();
        services.AddScoped<SettleTrustLedgerEdgesHandler>();
        services.AddScoped<MarkLedgerEdgesComposedHandler>();
        services.AddScoped<FindOccurrenceBySlotQueryHandler>();
        services.AddScoped<GetStudentMarkOnSlotQueryHandler>();
        services.AddScoped<GetOccurrenceStatusesBySlotIdsQueryHandler>();
        services.AddScoped<GetActOccurrenceQueryHandler>();
        services.AddScoped<GetSealedStudentPresenceQueryHandler>();
        services.AddScoped<IssueTrustSignalHandler>();
        services.AddScoped<FinishReflectionHandler>();
        services.AddScoped<GetPendingReflectionsForSubjectQueryHandler>();
        services.AddScoped<GetConductedClassCountQueryHandler>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        services.AddScoped<GetAttendedClassCountQueryHandler>();
        services.AddScoped<GetAttendedOccurrencesBySubjectQueryHandler>();
        services.AddScoped<GetConductedOccurrencesBySubjectQueryHandler>();
        services.AddScoped<GetStudentVisitsInTenantQueryHandler>();
        services.AddScoped<CountPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<ListPresentStudentsBySlotsQueryHandler>();
        services.AddScoped<GetAttendedSlotIdsBySubjectInTenantQueryHandler>();
        services.AddScoped<GetOccurrenceSlotsQueryHandler>();
        services.AddScoped<GetVisitSlotsQueryHandler>();
        // #6092, DEC-137 §4/§6 — the account-merge re-point step.
        services.AddScoped<ReassignAttendanceParticipantSubjectsOnMergeHandler>();
        services.AddScoped<ReassignAttendanceParticipantsOnClientsMergedHandler>();

        // DEC-059 — the background half of the Seal trigger (24h grace fallback).
        services.AddHeartbeatWorker<OccurrenceTimeoutService>(
            "attendance-occurrence-timeout", OccurrenceTimeoutService.SweepInterval);

        return services;
    }
}
