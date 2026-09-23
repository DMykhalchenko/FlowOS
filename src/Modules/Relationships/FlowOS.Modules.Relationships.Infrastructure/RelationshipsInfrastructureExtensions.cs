// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Relationships.Infrastructure;

public static class RelationshipsInfrastructureExtensions
{
    public static IServiceCollection AddRelationshipsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<RelationshipsDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IStudentProfileRepository, EfStudentProfileRepository>();
        services.AddScoped<IEdgeRepository, EfEdgeRepository>();
        services.AddScoped<ITeacherClientRepository, EfTeacherClientRepository>();

        services.AddScoped<ProvisionStudentProfileHandler>();
        services.AddScoped<ActivateStudentFacetHandler>();
        services.AddScoped<SetStudentDisciplinePreferencesHandler>();
        services.AddScoped<SetStudentLocationHandler>();
        services.AddScoped<SetStudentDisplayNameHandler>();
        services.AddScoped<GetStudentProfileHandler>();
        services.AddScoped<EstablishTeacherEdgeHandler>();
        services.AddScoped<SeverTeacherEdgeHandler>();
        services.AddScoped<FollowStudioHandler>();
        services.AddScoped<UnfollowStudioHandler>();
        services.AddScoped<RevokeRelationshipChannelHandler>();
        services.AddScoped<GetStudentsForTeacherHandler>();
        services.AddScoped<GetTeachersWithOpenChannelForStudentHandler>();
        services.AddScoped<GetNewStudentsForTeacherHandler>();
        services.AddScoped<AddEventParticipantToClientBaseHandler>();
        services.AddScoped<FollowActorHandler>();
        services.AddScoped<UnfollowActorHandler>();
        services.AddScoped<GetFollowedActorsHandler>();
        services.AddScoped<GetFollowersHandler>();
        services.AddScoped<IsFollowingHandler>();
        services.AddScoped<BlockFollowerHandler>();
        services.AddScoped<UnblockFollowerHandler>();
        services.AddScoped<AppendTeacherClientActHandler>();
        services.AddScoped<SetTeacherClientVisibilityHandler>();
        services.AddScoped<GetClientRelationshipsForTeacherHandler>();

        services.AddScoped<IEmptinessProbe, StudentProfileEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, FollowEdgeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, FollowBlockEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherStudentEdgeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherClientActEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, TeacherClientProfileEmptinessProbe>();

        return services;
    }
}
