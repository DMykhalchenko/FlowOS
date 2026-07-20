using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Memberships.Infrastructure;

public static class MembershipsInfrastructureExtensions
{
    public static IServiceCollection AddMembershipsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Memberships")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Memberships' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<MembershipsDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IMembershipRepository, MembershipRepository>();
        services.AddScoped<CreateMembershipHandler>();
        services.AddScoped<UpdateMembershipHandler>();
        services.AddScoped<SuspendMembershipHandler>();
        services.AddScoped<ConsumeVisitHandler>();
        services.AddScoped<GetClientMembershipsQueryHandler>();
        // #3093 — GetUsableMembershipQueryHandler is deliberately NOT registered here yet.
        //
        // It has no caller until #3096 threads the membership through the booking paths, and a handler
        // registered without one is precisely the defect this repo keeps producing — OrphanedHandlerGuard
        // (#2559) exists to stop the twentieth instance of it, and it caught this one. Registering it
        // "ready for later" would have made this change an example of the very bug #3093 is about.
        //
        // #3096 adds the AddScoped line together with the caller, so the two land in one commit.
        services.AddScoped<GetTenantMembershipsInWindowQueryHandler>();
        services.AddScoped<GetMembershipForEditHandler>();
        services.AddScoped<GetActiveMembershipQueryHandler>();
        services.AddScoped<GetClientMembershipsAcrossTenantsQueryHandler>();

        return services;
    }
}
