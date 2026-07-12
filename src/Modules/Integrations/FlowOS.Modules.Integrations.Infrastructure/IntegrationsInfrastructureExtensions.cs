using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Registry;
using FlowOS.Modules.Integrations.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Integrations.Infrastructure;

public static class IntegrationsInfrastructureExtensions
{
    public static IServiceCollection AddIntegrationsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Integrations")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Integrations' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<IntegrationsDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<ITenantIntegrationRepository, TenantIntegrationRepository>();
        services.AddScoped<IExternalAccountRepository, ExternalAccountRepository>();
        services.AddScoped<IIntegrationEventLogger, EfIntegrationEventLogger>();
        services.AddSingleton<IOAuthStateStore, InMemoryOAuthStateStore>();
        services.AddSingleton<IIntegrationFeatureFlags, StaticIntegrationFeatureFlags>();
        services.AddSingleton<IProviderCapabilityRegistry, ProviderCapabilityRegistry>();
        services.AddSingleton<ITenantContextAccessor, ScopedTenantContextAccessor>();
        var dpKeyPath = configuration["DataProtection:KeyPath"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "flowos", "dp-keys");

        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeyPath))
            .SetApplicationName("FlowOS");
        services.AddScoped<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();
        services.AddScoped<TenantIntegrationAdminStatusQueryHandler>();
        services.AddScoped<DisableTenantIntegrationHandler>();

        return services;
    }
}
