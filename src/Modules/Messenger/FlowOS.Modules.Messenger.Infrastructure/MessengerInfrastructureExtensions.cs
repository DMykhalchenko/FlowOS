// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Application.Security;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using FlowOS.Modules.Messenger.Infrastructure.PlatformAdmin;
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
            .UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning)));

        services.AddScoped<IMessengerIdentityBindingRepository, MessengerIdentityBindingRepository>();
        services.AddScoped<IMessengerPageConnectionRepository, MessengerPageConnectionRepository>();
        services.AddScoped<IMessengerLinkCodeRepository, MessengerLinkCodeRepository>();
        services.AddScoped<IPlatformMessengerBindingRepository, PlatformMessengerBindingRepository>();
        services.AddScoped<IPractitionerInstagramConnectionRepository, PractitionerInstagramConnectionRepository>();
        services.AddScoped<CompletePractitionerInstagramConnectHandler>();
        services.AddScoped<DisconnectPractitionerInstagramHandler>();
        services.AddScoped<GetPractitionerInstagramHandler>();
        services.AddScoped<IEmptinessProbe, MessengerIdentityBindingEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, MessengerLinkCodeEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PlatformMessengerBindingEmptinessProbe>();
        services.AddScoped<IEmptinessProbe, PractitionerInstagramConnectionEmptinessProbe>();
        services.AddScoped<RevokeMessengerIdentityBindingHandler>();
        // CompleteMessengerPersonConnectHandler is deliberately absent: #3854 retired that flow, and
        // #3858's link-code + inbound webhook (BindMessengerIdentityHandler) replaces it — including the
        // create/reconnect job CreateActiveMessengerIdentityBindingHandler used to do, which is why #4902
        // deleted that handler outright rather than redirecting its KnownOrphans entry to a new issue: it
        // has no gap left to fill, its replacement already ships. Only the studio page-connect half survives.
        services.AddScoped<CompleteMessengerPageConnectHandler>();
        services.AddScoped<CompleteMetaBusinessConnectHandler>();
        services.AddScoped<ConnectMessengerPageHandler>();
        services.AddScoped<DisconnectMessengerPageHandler>();
        services.AddScoped<MarkMessengerPageDegradedHandler>();
        services.AddScoped<MarkMessengerPageHealthyHandler>();
        services.AddScoped<IMessengerPersonErasureStore, MessengerPersonErasureStore>();
        services.AddScoped<ErasePersonMessengerDataHandler>();

        // #3858 — the corrected link-code + inbound-webhook design.
        services.AddScoped<IssueMessengerLinkCodeHandler>();
        services.AddScoped<ConsumeMessengerLinkCodeHandler>();
        services.AddScoped<BindMessengerIdentityHandler>();
        services.AddScoped<IMessengerWebhookProcessor, MessengerWebhookProcessor>();

        // #7121 / DEC-167 — the person-level binding on the platform Page. The Page itself is configuration
        // plus a secret (owner ruling), bound once and read as a plain object by the handlers.
        services.Configure<PlatformMessengerOptions>(configuration.GetSection(PlatformMessengerOptions.SectionName));
        services.AddScoped(sp => sp.GetRequiredService<IOptions<PlatformMessengerOptions>>().Value);
        services.AddScoped<IssuePlatformMessengerBindingHandler>();
        services.AddScoped<RevokePlatformMessengerBindingHandler>();
        services.AddScoped<GetPlatformMessengerStateHandler>();
        services.AddScoped<PlatformMessengerInboundHandler>();

        // #3707 — the Meta Graph API adapter. DEC-064: one shared FlowOS Meta App, so credentials and
        // the template catalogue are both platform-level configuration, never per-tenant.
        services.Configure<MetaAppOptions>(configuration.GetSection("Meta"));
        // #3864 — validated ON START, not per send: a bad tag or missing copy is a deployment fault, and
        // discovering it one undelivered notification at a time is how it stayed invisible until now.
        services.AddOptions<MessengerTemplateOptions>()
            .Bind(configuration.GetSection("Messenger"))
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<MessengerTemplateOptions>, MessengerTemplateOptionsValidator>();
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
        services.AddHttpClient<IInstagramLoginClient, InstagramLoginClient>();
        services.AddHttpClient<IMessengerSender, MetaGraphMessengerSender>();
        services.AddHttpClient<IPlatformMessengerSender, MetaGraphPlatformMessengerSender>();

        return services;
    }
}
