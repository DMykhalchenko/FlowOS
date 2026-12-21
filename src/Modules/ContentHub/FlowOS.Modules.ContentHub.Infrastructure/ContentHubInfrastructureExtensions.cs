// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Infrastructure.Persistence;
using FlowOS.Modules.ContentHub.Infrastructure.PlatformAdmin;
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

        services.AddDbContext<ContentHubDbContext>(options => options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString)));

        services.AddDbContext<ContentHubPlatformDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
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
        services.AddScoped<IEmptinessProbe, PlatformContentPageEmptinessProbe>();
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

        // The four authoring handlers, registered here in the same change as the surface that resolves
        // them (#3553) — LegalDocumentAdminClient, behind /platform/legal. #3567 shipped them
        // deliberately unregistered because a handler in DI that nobody resolves claims to be wired
        // while being unreachable, and neither a test nor a screenshot can see the difference when
        // there is no button (#2559, OrphanedHandlerGuardTests). If that surface is ever retired, these
        // four lines go with it rather than being left behind.
        services.AddScoped<DraftLegalDocumentVersionHandler>();
        services.AddScoped<SetLegalDocumentTranslationHandler>();
        services.AddScoped<PublishLegalDocumentHandler>();
        services.AddScoped<ActivateAnnouncedLegalDocumentsHandler>();
        services.AddScoped<GetLegalDocumentVersionsQueryHandler>();

        return services;
    }
}
