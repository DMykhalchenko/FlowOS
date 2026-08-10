using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Messenger.Infrastructure;

public static class MessengerInfrastructureExtensions
{
    public static IServiceCollection AddMessengerModule(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Messenger")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Messenger' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<MessengerDbContext>(options => options
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        services.AddScoped<IMessengerIdentityBindingRepository, MessengerIdentityBindingRepository>();
        services.AddScoped<IMessengerPageConnectionRepository, MessengerPageConnectionRepository>();
        services.AddScoped<CreateActiveMessengerIdentityBindingHandler>();
        services.AddScoped<RevokeMessengerIdentityBindingHandler>();
        services.AddScoped<CompleteMessengerPersonConnectHandler>();
        services.AddScoped<ConnectMessengerPageHandler>();
        services.AddScoped<DisconnectMessengerPageHandler>();
        services.AddScoped<MarkMessengerPageDegradedHandler>();
        services.AddScoped<MarkMessengerPageHealthyHandler>();

        // #3707 — the Meta Graph API adapter. DEC-064: one shared FlowOS Meta App, so credentials and
        // the template catalogue are both platform-level configuration, never per-tenant.
        services.Configure<MetaAppOptions>(configuration.GetSection("Meta"));
        services.Configure<MessengerTemplateOptions>(configuration.GetSection("Messenger"));
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<MessengerTemplateOptions>>().Value);
        services.AddSingleton<IMessengerTemplateRegistry, MessengerTemplateRegistry>();

        // Same discipline as the Integrations/Payments modules — one DataProtection registration per
        // module's own purpose namespace, so a key compromise in one cannot decrypt another's secrets.
        var dpKeyPath = configuration["DataProtection:KeyPath"]
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "flowos", "dp-keys");
        services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeyPath))
            .SetApplicationName("FlowOS");
        services.AddScoped<ICredentialEncryptionService, DataProtectionCredentialEncryptionService>();

        services.AddHttpClient<IMetaOAuthClient, MetaGraphOAuthClient>();
        services.AddHttpClient<IMessengerSender, MetaGraphMessengerSender>();

        return services;
    }
}
