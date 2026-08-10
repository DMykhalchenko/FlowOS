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
        // #3096 — registered in the SAME commit as its caller (`UsableMembershipLookup`), never before.
        //
        // #3093 deliberately left this line out: a handler registered with nothing calling it is the exact
        // defect that issue is about, and OrphanedHandlerGuard (#2559) exists to stop the twentieth
        // instance of it. Wiring it up "ready for later" would have made that fix an example of its own bug.
        services.AddScoped<GetUsableMembershipQueryHandler>();
        // #3802 — the plural primitive GetUsableMembershipQueryHandler now delegates to. Registered with a
        // caller in the same commit (#3096 rule): the CRM client card resolves it directly.
        services.AddScoped<GetUsableMembershipsQueryHandler>();
        services.AddScoped<GetTenantMembershipsInWindowQueryHandler>();
        services.AddScoped<GetMembershipForEditHandler>();
        services.AddScoped<GetActiveMembershipQueryHandler>();
        services.AddScoped<GetClientMembershipsAcrossTenantsQueryHandler>();

        return services;
    }
}
