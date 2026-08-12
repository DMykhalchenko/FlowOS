using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Infrastructure.Persistence;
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

        services.AddScoped<MarkAttendanceHandler>();
        services.AddScoped<GetAttendanceByBookingQueryHandler>();
        services.AddScoped<OpenActOccurrenceHandler>();
        services.AddScoped<OpenOccurrenceOnScheduleHandler>();
        services.AddScoped<RecordTeacherPresentHandler>();
        services.AddScoped<RecordStudentPresentHandler>();
        // #3241 — RemoveWalkInPartHandler is NOT registered here: it is registered with its Web caller in the
        // wiring slice (#3241 slice c), so it never sits as an OrphanedHandlerGuard orphan (a handler DI knows
        // but nobody resolves). Slice a (#3242) ships the domain + command only.
        // #3088 — self-attested presence + host arbitration.
        services.AddScoped<ConfirmOwnPresenceHandler>();
        services.AddScoped<DeclineOwnPresenceHandler>();
        services.AddScoped<SelfAttestAfterSealHandler>();
        services.AddScoped<JoinBySelfAttestHandler>();
        services.AddScoped<HostResolvePresenceHandler>();
        services.AddScoped<RecordPartNotFulfilledHandler>();
        services.AddScoped<SealActOccurrenceHandler>();
        services.AddScoped<TimeoutSealActOccurrenceHandler>();
        services.AddScoped<FindOccurrenceBySlotQueryHandler>();
        services.AddScoped<GetActOccurrenceQueryHandler>();
        services.AddScoped<IssueTrustSignalHandler>();
        services.AddScoped<GetPendingReflectionsForSubjectQueryHandler>();
        services.AddScoped<GetConductedClassCountQueryHandler>();
        services.AddScoped<GetConductedClassCountsQueryHandler>();
        services.AddScoped<GetAttendedClassCountQueryHandler>();
        services.AddScoped<GetAttendedOccurrencesBySubjectQueryHandler>();
        services.AddScoped<GetConductedOccurrencesBySubjectQueryHandler>();
        services.AddScoped<GetConductedDisciplineDistributionQueryHandler>();
        services.AddScoped<GetAttendedDisciplineDistributionQueryHandler>();

        // DEC-059 — the background half of the Seal trigger (24h grace fallback).
        services.AddHeartbeatWorker<OccurrenceTimeoutService>(
            "attendance-occurrence-timeout", OccurrenceTimeoutService.SweepInterval);

        return services;
    }
}
