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

        services.AddScoped<IContentPageRepository, ContentPageRepository>();
        services.AddScoped<CreateContentPageHandler>();
        services.AddScoped<UpdateContentPageHandler>();
        services.AddScoped<ChangeContentPageSlugHandler>();
        services.AddScoped<PublishContentPageHandler>();
        services.AddScoped<UnpublishContentPageHandler>();
        services.AddScoped<ArchiveContentPageHandler>();
        services.AddScoped<GetTenantContentPagesQueryHandler>();
        services.AddScoped<GetContentPageQueryHandler>();
        services.AddScoped<GetPublishedPageBySlugQueryHandler>();

        return services;
    }
}
