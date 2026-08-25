// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Feeds;
using FlowOS.BuildingBlocks.Application.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Feeds;
using FlowOS.BuildingBlocks.Infrastructure.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.Feeds;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Registry;
using FlowOS.Modules.Integrations.Application.GoogleCalendar;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Infrastructure.GoogleCalendar;
using FlowOS.Modules.Integrations.Infrastructure.Logging;
using FlowOS.Modules.Integrations.Infrastructure.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Infrastructure.Registry;
using FlowOS.Modules.Integrations.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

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
        services.AddScoped<ITenantFeedTokenRepository, TenantFeedTokenRepository>();
        services.TryAddSingleton<IFeedTokenGenerator, FeedTokenGeneratorAdapter>();
        services.AddScoped<GetTenantFeedTokenByValueHandler>();
        services.AddScoped<IIntegrationEventLogger, EfIntegrationEventLogger>();
        // TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4410) — no dedicated retry/timeout policy: this adapter
        // is consumed by the outbox drain path, which already retries the whole handler on failure
        // (docs/architecture/integration-guidelines.md "Retry baseline"), so a second retry layer here
        // would double-retry the same transient failure.
        services.AddHttpClient<IGoogleCalendarAdapter, GoogleCalendarAdapter>();
        // #3026 — RECORDED, NOT RESOLVED. This store holds the OAuth state parameter between the redirect
        // out to the provider and the callback back in. In memory that survives neither a restart nor a
        // second instance: the app is deployed as a single container today, so it happens to work, and it
        // would break the moment a deploy lands mid-flow or a second replica answers the callback.
        //
        // A real connect flow needs a durable store, and that decision belongs to #3173 (#1313 shipped the
        // health+revoke half and deferred connect to it) rather than to a testing task. Left as it is on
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
        services.AddScoped<EnableTenantFeedTokenHandler>();
        services.AddScoped<RegenerateTenantFeedTokenHandler>();
        services.AddScoped<DisableTenantFeedTokenHandler>();
        services.AddScoped<GetTenantFeedTokenForActorHandler>();
        services.AddScoped<ActivateTenantCalendarSyncHandler>();
        services.AddScoped<DeactivateTenantCalendarSyncHandler>();
        services.AddScoped<ITenantCalendarSyncRecordRepository, TenantCalendarSyncRecordRepository>();
        services.AddScoped<SyncSessionToCalendarHandler>();
        services.AddScoped<RemoveSessionFromCalendarHandler>();
        services.AddScoped<UpdateSessionCalendarEventHandler>();

        // #3026 asked for ConnectExternalProviderHandler and DisconnectExternalProviderHandler to be
        // registered here. They are NOT, deliberately — the task's DoD conflicts with a guard that is
        // right, and the guard wins.
        //
        // OrphanedHandlerGuardTests (#2559) refuses a handler registered in DI with no caller: nineteen
        // such handlers already exist, each one a feature nobody can reach, and the guard stops a
        // twentieth. Registering these two would have created exactly that — no endpoint resolves either,
        // so the registration would not have made the flow reachable. It would only have made unreachable
        // code LOOK wired, which is the defect the guard was written for.
        //
        // I argued the opposite in the first draft ("it leaves the remaining gap visible") and was wrong:
        // an unregistered handler fails loudly the moment someone tries to resolve it, while a registered
        // one with no caller fails silently forever. Wire them WITH the endpoint that calls them.
        //
        // That endpoint is #3173's, not #1313's (#3933): #1313 shipped the health-view + disconnect/revoke
        // half of the settings tab and deferred the CONNECT half — Google & Meta challenge+callback, a
        // durable OAuth state store, live health probes — to #3173, which is open and names these three
        // handlers in its criteria. RefreshExternalTokenHandler belongs to the same flow: nothing can
        // refresh a token that no flow ever obtained. Read #3173 before deleting any of them.

        return services;
    }
}
