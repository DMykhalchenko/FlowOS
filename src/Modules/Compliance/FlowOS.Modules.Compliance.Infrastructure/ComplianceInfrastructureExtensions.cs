// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Compliance.Application.Queries;
using FlowOS.Modules.Compliance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Modules.Compliance.Infrastructure;

public static class ComplianceInfrastructureExtensions
{
    public static IServiceCollection AddComplianceInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Platform")
            ?? throw new InvalidOperationException(
                "Connection string 'Platform' is required but not configured.");

        services.AddDbContext<ComplianceDbContext>(options =>
            options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString), npgsql =>
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")));

        services.AddScoped<IContactDisclosureRepository, EfContactDisclosureRepository>();
        services.AddScoped<RecordContactDisclosureHandler>();

        services.AddScoped<IPlatformContactDisclosureRepository, EfPlatformContactDisclosureRepository>();
        services.AddScoped<RecordPlatformContactDisclosureHandler>();

        return services;
    }
}
