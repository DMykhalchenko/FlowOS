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
        services.AddScoped<GetTenantMembershipsInWindowQueryHandler>();
        services.AddScoped<GetMembershipForEditHandler>();
        services.AddScoped<GetActiveMembershipQueryHandler>();
        services.AddScoped<GetClientMembershipsAcrossTenantsQueryHandler>();

        return services;
    }
}
