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
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "attendance")));

        services.AddScoped<IAttendanceRepository, AttendanceRecordRepository>();
        services.AddScoped<IActOccurrenceRepository, ActOccurrenceRepository>();
        services.AddScoped<IPresenceProof, MutualConfirmationPresenceProof>();
        services.AddScoped<IEmptinessProbe, AttendanceOccurrenceEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, AttendanceRecordEmptinessProbe>();

        services.AddScoped<GetAttendanceByBookingQueryHandler>();
        services.AddScoped<OpenActOccurrenceHandler>();
        services.AddScoped<OpenOccurrenceOnScheduleHandler>();
        services.AddScoped<RecordTeacherPresentHandler>();
        services.AddScoped<RecordStudentPresentHandler>();
        // #3932 — slice c finally landed, so this is registered in the same commit that consumes it (#3096
        // rule). The comment that stood here promised exactly that and was kept by nothing for three weeks:
        // #3241 closed with only its domain slices done, and «прибрати» had no route to a user.
        services.AddScoped<RemoveWalkInPartHandler>();
        // #3088 — self-attested presence + host arbitration.
        services.AddScoped<ConfirmOwnPresenceHandler>();
        services.AddScoped<DeclineOwnPresenceHandler>();
        services.AddScoped<SelfAttestAfterSealHandler>();
        services.AddScoped<JoinBySelfAttestHandler>();
        services.AddScoped<CorroborateWalkInAfterSealHandler>();
        services.AddScoped<HostResolvePresenceHandler>();
        services.AddScoped<RecordPartNotFulfilledHandler>();
        services.AddScoped<SealActOccurrenceHandler>();
        services.AddScoped<TimeoutSealActOccurrenceHandler>();
        services.AddScoped<SettleTrustLedgerEdgesHandler>();
        services.AddScoped<FindOccurrenceBySlotQueryHandler>();
        services.AddScoped<GetActOccurrenceQueryHandler>();
        services.AddScoped<IssueTrustSignalHandler>();
        services.AddScoped<GetPendingReflectionsForSubjectQueryHandler>();
        services.AddScoped<GetConductedClassCountQueryHandler>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        services.AddScoped<GetAttendedClassCountQueryHandler>();
        services.AddScoped<GetAttendedOccurrencesBySubjectQueryHandler>();
        services.AddScoped<GetConductedOccurrencesBySubjectQueryHandler>();

        // DEC-059 — the background half of the Seal trigger (24h grace fallback).
        services.AddHeartbeatWorker<OccurrenceTimeoutService>(
            "attendance-occurrence-timeout", OccurrenceTimeoutService.SweepInterval);

        return services;
    }
}
