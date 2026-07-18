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
        // #3026 — RECORDED, NOT RESOLVED. This store holds the OAuth state parameter between the redirect
        // out to the provider and the callback back in. In memory that survives neither a restart nor a
        // second instance: the app is deployed as a single container today, so it happens to work, and it
        // would break the moment a deploy lands mid-flow or a second replica answers the callback.
        //
        // A real connect flow needs a durable store, and that decision belongs to the #1313 decomposition
        // (which owns the connect/disconnect surface) rather than to a testing task. Left as it is on
        // purpose — quietly swapping in a database-backed store here would settle a design question in a
        // commit whose subject is "add tests", which is how decisions stop being visible.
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

        // #3026 — these two were written and never registered, so nothing could resolve them and no route
        // could reach them: dead code that reads as a finished connect/disconnect flow. Registering them
        // does NOT make the flow reachable — there is still no endpoint calling either, and the OAuth
        // state store is in-memory (see the note on IOAuthStateStore below). It removes one of the two
        // reasons it cannot work, and leaves the remaining gap visible instead of hidden behind a DI
        // error nobody would ever see.
        services.AddScoped<ConnectExternalProviderHandler>();
        services.AddScoped<DisconnectExternalProviderHandler>();

        return services;
    }
}
