using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.CRM.Infrastructure;

public static class CrmInfrastructureExtensions
{
    public static IServiceCollection AddCrmInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("CRM")
            ?? configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'CRM' or fallback 'Platform' is required but not configured.");

        services.AddDbContext<CrmDbContext>(options => options.UseNpgsql(connectionString));

        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<CreateClientHandler>();
        services.AddScoped<InactivateClientHandler>();
        services.AddScoped<GetClientQueryHandler>();
        services.AddScoped<EraseClientDataHandler>();

        return services;
    }
}
