// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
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

        services.AddDbContext<PractitionerDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IPractitionerProfileRepository, EfPractitionerProfileRepository>();
        services.AddScoped<ITrustLedgerRepository, EfTrustLedgerRepository>();
        services.AddScoped<IDisciplineMasteryRepository, EfDisciplineMasteryRepository>();
        services.AddScoped<IStudioCollaborationRepository, EfStudioCollaborationRepository>();
        services.AddScoped<IHostFacetRepository, EfHostFacetRepository>();

        services.AddScoped<CreatePractitionerProfileHandler>();
        services.AddScoped<ActivatePractitionerProfileHandler>();
        services.AddScoped<SuspendPractitionerProfileHandler>();
        services.AddScoped<AddDisciplineHandler>();
        services.AddScoped<GrantDisciplineBaseMasteryHandler>();
        services.AddScoped<RecordDisciplineMasteryIncrementHandler>();
        services.AddScoped<GetDisciplineMasteryHandler>();
        services.AddScoped<RemoveDisciplineHandler>();
        services.AddScoped<SetPractitionerDisciplinesHandler>();
        services.AddScoped<GetOwnPractitionerProfileHandler>();
        services.AddScoped<GetPractitionerProfileHandler>();
        services.AddScoped<GetPractitionersByDisciplineHandler>();
        services.AddScoped<GetPractitionersByActorIdsHandler>();
        services.AddScoped<GetDisciplineTaxonomyHandler>();
        services.AddScoped<SearchPractitionersHandler>();
        services.AddScoped<GetPublicProfileBySlugHandler>();
        services.AddScoped<SetSlugHandler>();
        services.AddScoped<SetPractitionerLocationHandler>();
        services.AddScoped<SetPractitionerDisplayNameHandler>();
        services.AddScoped<SetPractitionerBioHandler>();
        services.AddScoped<SetPractitionerPracticeSinceHandler>();
        services.AddScoped<AddGalleryItemHandler>();
        services.AddScoped<RemoveGalleryItemHandler>();
        services.AddScoped<SetDefaultGalleryItemHandler>();

        services.AddSingleton<IDisciplineTaxonomyReader>(_ =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config", "disciplines", "taxonomy.json");
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"Discipline taxonomy not found at '{path}'. Ensure config/disciplines/ ships to the app output directory.");

            return JsonDisciplineTaxonomyReader.FromJson(File.ReadAllText(path));
        });

        // DEC-030 A — load governed weights from versioned JSON under CODEOWNERS (config/trust/),
        // read-only at startup. Resolved lazily; nothing appends in M6 (handler is test-only until M7).
        services.AddSingleton<ITrustWeightConfig>(_ =>
        {
            var path = Path.Combine(AppContext.BaseDirectory, "config", "trust", "weights.neutral-v1.json");
            if (!File.Exists(path))
                throw new InvalidOperationException(
                    $"Governed trust weights config not found at '{path}'. Ensure config/trust/ ships to the app output directory.");

            return JsonTrustWeightConfig.FromJson(File.ReadAllText(path));
        });
        services.AddScoped<OpenTrustLedgerHandler>();
        services.AddScoped<AppendActEntryHandler>();
        services.AddScoped<GetTrustLedgerHandler>();
        services.AddScoped<GetTrustLedgerEntriesHandler>();
        services.AddScoped<GetTrustByRoleHandler>();
        services.AddScoped<GetPracticeQualitiesHandler>();

        services.AddScoped<ActivateHostFacetForEventHandler>();
        services.AddScoped<RecordHostFacetConfirmationHandler>();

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
        services.AddScoped<GetIsIndependentPractitionerHandler>();

        return services;
    }
}
