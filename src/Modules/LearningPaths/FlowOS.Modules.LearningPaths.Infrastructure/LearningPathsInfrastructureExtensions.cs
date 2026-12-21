// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using FlowOS.Modules.LearningPaths.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.LearningPaths.Infrastructure;

public static class LearningPathsInfrastructureExtensions
{
    public static IServiceCollection AddLearningPathsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("LearningPaths")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'LearningPaths' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<LearningPathsDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<ILearningPathRepository, LearningPathRepository>();
        services.AddScoped<CreateLearningPathHandler>();
        services.AddScoped<AddStepHandler>();
        services.AddScoped<ReorderStepsHandler>();
        services.AddScoped<RemoveStepHandler>();
        services.AddScoped<SetStepDisciplineHandler>();
        services.AddScoped<SetStepSeriesHandler>();
        services.AddScoped<PublishLearningPathHandler>();
        services.AddScoped<UnpublishLearningPathHandler>();
        services.AddScoped<ArchiveLearningPathHandler>();
        services.AddScoped<ChangeLearningPathFormHandler>();
        services.AddScoped<SetPlanDisciplinesHandler>();
        services.AddScoped<RaiseEnrollmentLevelHandler>();
        services.AddScoped<RecordEnrollmentHoursHandler>();
        services.AddScoped<RecordHoursForAttendanceHandler>();
        services.AddScoped<GetOwnedLearningPathsQueryHandler>();
        services.AddScoped<GetPublishedLearningPathQueryHandler>();
        services.AddScoped<GetPublicPlansQueryHandler>();
        services.AddScoped<GetLearningPathQueryHandler>();
        services.AddScoped<GetLearningPathStepsQueryHandler>();

        services.AddScoped<IEnrollmentRepository, EnrollmentRepository>();
        services.AddScoped<IPractitionerStudentFact, PractitionerPlanStudentFact>();
        services.AddScoped<EnrolStudentHandler>();
        services.AddScoped<MarkStepCompleteHandler>();
        services.AddScoped<CompleteStepsForAttendanceHandler>();
        services.AddScoped<GetClassStepCreditQueryHandler>();
        services.AddScoped<WithdrawEnrollmentHandler>();
        services.AddScoped<GetStudentEnrollmentsQueryHandler>();
        services.AddScoped<GetEnrollmentProgressQueryHandler>();
        services.AddScoped<GetEnrollmentsForLearningPathQueryHandler>();
        services.AddScoped<GetEnrollmentsForSubjectsQueryHandler>();
        services.AddScoped<GetStudentCountsForOwnerQueryHandler>();

        // #6305, DEC-146 (item 5 is DEC-154's) — the module holds person references of its own (teacher plans, actor enrolments),
        // so it now takes part in the account merge and the emptiness indicator.
        services.AddScoped<MoveLearningPathsOnMergeHandler>();
        services.AddScoped<MoveEnrollmentsOnClientsMergedHandler>();
        services.AddScoped<IEmptinessProbe, LearningPathsActorEmptinessProbe>();

        return services;
    }
}
