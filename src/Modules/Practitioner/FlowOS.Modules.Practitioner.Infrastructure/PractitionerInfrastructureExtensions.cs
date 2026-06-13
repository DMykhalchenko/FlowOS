using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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

        services.AddDbContext<PractitionerDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IPractitionerProfileRepository, EfPractitionerProfileRepository>();
        services.AddScoped<ITrustLedgerRepository, EfTrustLedgerRepository>();
        services.AddScoped<IStudioCollaborationRepository, EfStudioCollaborationRepository>();

        services.AddScoped<CreatePractitionerProfileHandler>();
        services.AddScoped<ActivatePractitionerProfileHandler>();
        services.AddScoped<SuspendPractitionerProfileHandler>();
        services.AddScoped<AddDisciplineHandler>();
        services.AddScoped<RemoveDisciplineHandler>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetPractitionerProfileHandler>();
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPublicProfileBySlugHandler>();
        services.AddScoped<SetSlugHandler>();

        services.AddSingleton<ITrustWeightConfig, NeutralTrustWeightConfig>();
        services.AddScoped<OpenTrustLedgerHandler>();
        services.AddScoped<AppendActEntryHandler>();
        services.AddScoped<GetTrustLedgerHandler>();
        services.AddScoped<GetTrustLedgerEntriesHandler>();

        services.AddScoped<InviteCollaborationHandler>();
        services.AddScoped<AcceptCollaborationHandler>();
        services.AddScoped<DeclineCollaborationHandler>();
        services.AddScoped<WithdrawCollaborationHandler>();
        services.AddScoped<PauseCollaborationHandler>();
        services.AddScoped<ResumeCollaborationHandler>();
        services.AddScoped<EndCollaborationHandler>();
        services.AddScoped<GrantPorukaHandler>();
        services.AddScoped<GetCollaborationHandler>();
        services.AddScoped<GetCollaborationsByActorHandler>();
        services.AddScoped<GetCollaborationsByTenantHandler>();

        return services;
    }
}
