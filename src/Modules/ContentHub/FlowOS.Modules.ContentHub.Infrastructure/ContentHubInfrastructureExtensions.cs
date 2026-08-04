using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.ContentHub.Infrastructure;

public static class ContentHubInfrastructureExtensions
{
    public static IServiceCollection AddContentHubInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("ContentHub")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'ContentHub' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<ContentHubDbContext>(options => options.UseNpgsql(connectionString));

        services.AddDbContext<ContentHubPlatformDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history_platform", "content_hub")));

        services.AddScoped<IContentPageRepository, ContentPageRepository>();
        services.AddScoped<CreateContentPageHandler>();
        services.AddScoped<UpdateContentPageHandler>();
        services.AddScoped<ChangeContentPageSlugHandler>();
        services.AddScoped<PublishContentPageHandler>();
        services.AddScoped<UnpublishContentPageHandler>();
        services.AddScoped<ArchiveContentPageHandler>();
        services.AddScoped<GetTenantContentPagesQueryHandler>();
        services.AddScoped<GetAllTenantContentPagesQueryHandler>();
        services.AddScoped<GetContentPageQueryHandler>();
        services.AddScoped<GetPublishedPageBySlugQueryHandler>();

        services.AddScoped<IPlatformContentPageRepository, PlatformContentPageRepository>();
        services.AddScoped<CreatePlatformContentPageHandler>();
        services.AddScoped<UpdatePlatformContentPageHandler>();
        services.AddScoped<ChangePlatformContentPageSlugHandler>();
        services.AddScoped<PublishPlatformContentPageHandler>();
        services.AddScoped<UnpublishPlatformContentPageHandler>();
        services.AddScoped<ArchivePlatformContentPageHandler>();
        services.AddScoped<GetPlatformContentPagesQueryHandler>();
        services.AddScoped<GetPlatformContentPageQueryHandler>();
        services.AddScoped<GetPublishedPlatformPageBySlugQueryHandler>();

        services.AddScoped<ILegalDocumentRepository, LegalDocumentRepository>();
        services.AddScoped<GetPublishedLegalDocumentQueryHandler>();

        // The four authoring handlers (#3567) are NOT registered here yet, deliberately.
        //
        // They have no caller until the authoring surface lands (#3553), and OrphanedHandlerGuardTests
        // is right to refuse that combination: a handler registered in DI and resolved by nobody claims
        // to be wired while being unreachable, and neither a test nor a screenshot can see the
        // difference because there is no button (#2559). Its allowlist is for the nineteen that already
        // exist, not a place to put new ones.
        //
        // So registration travels WITH the caller: #3553 adds
        //   DraftLegalDocumentVersionHandler · SetLegalDocumentTranslationHandler
        //   PublishLegalDocumentHandler · GetLegalDocumentVersionsQueryHandler
        // in the same change as the pages that resolve them. Until then they are library code with unit
        // tests, which is what they honestly are — not a wired feature nobody can reach.

        return services;
    }
}
