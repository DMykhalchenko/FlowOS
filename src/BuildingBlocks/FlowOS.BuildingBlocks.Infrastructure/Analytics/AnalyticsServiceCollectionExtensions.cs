// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

public static class AnalyticsServiceCollectionExtensions
{
    public static IServiceCollection AddAnalyticsProjection(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AnalyticsDbContext>(options => options.UseNpgsql(FlowOS.BuildingBlocks.Infrastructure.Persistence.FlowOsNpgsql.DataSource(connectionString)));
        services.AddScoped<AnalyticsProjector>();
        // #5990 — the first reader of either rollup table.
        services.AddScoped<FlowOS.BuildingBlocks.Application.Analytics.IPlatformMetricsAnalyticsReader,
            PlatformMetricsAnalyticsReader>();
        // #4634 — IAnalyticsDimensionExtractor implementations are registered by the module that owns
        // the events they classify (e.g. PaymentsInfrastructureExtensions registers
        // PaymentsFunnelDimensionExtractor), not here: this shared-kernel extension must not reference a
        // specific module's event taxonomy.
        services.AddHeartbeatWorker<AnalyticsProjectionWorker>(
            "analytics-projection", AnalyticsProjectionWorker.ProjectionInterval);

        return services;
    }
}
