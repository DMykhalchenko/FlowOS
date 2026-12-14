// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure;

public static class DeveloperPlatformInfrastructureExtensions
{
    public static IServiceCollection AddDeveloperPlatformInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<DeveloperPlatformDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IDeveloperAccountRepository, EfDeveloperAccountRepository>();
        services.AddScoped<IAppRegistrationRepository, EfAppRegistrationRepository>();
        services.AddScoped<ITenantAppInstallationRepository, EfTenantAppInstallationRepository>();
        services.AddScoped<IOutboxEventHandler, ForceRevokeOnDeveloperSuspendedHandler>();
        services.AddScoped<IEmptinessProbe, DeveloperAccountEmptinessProbe>();

        return services;
    }
}
