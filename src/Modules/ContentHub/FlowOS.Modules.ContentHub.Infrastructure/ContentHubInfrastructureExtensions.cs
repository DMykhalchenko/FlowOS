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
        services.AddScoped<GetLegalDocumentVersionsQueryHandler>();
        services.AddScoped<DraftLegalDocumentVersionHandler>();
        services.AddScoped<SetLegalDocumentTranslationHandler>();
        services.AddScoped<PublishLegalDocumentHandler>();

        return services;
    }
}
