// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

public static class AnalyticsServiceCollectionExtensions
{
    public static IServiceCollection AddAnalyticsProjection(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AnalyticsDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<AnalyticsProjector>();
        services.AddSingleton<IAnalyticsDimensionExtractor, PaymentsFunnelDimensionExtractor>();
        services.AddHeartbeatWorker<AnalyticsProjectionWorker>(
            "analytics-projection", AnalyticsProjectionWorker.ProjectionInterval);

        return services;
    }
}
