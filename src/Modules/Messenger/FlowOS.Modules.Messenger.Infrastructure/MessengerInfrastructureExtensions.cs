using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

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
        services.AddScoped<ConnectMessengerPageHandler>();
        services.AddScoped<DisconnectMessengerPageHandler>();
        services.AddScoped<MarkMessengerPageDegradedHandler>();
        services.AddScoped<MarkMessengerPageHealthyHandler>();

        return services;
    }
}
