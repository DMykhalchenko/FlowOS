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
        // #4634 — IAnalyticsDimensionExtractor implementations are registered by the module that owns
        // the events they classify (e.g. PaymentsInfrastructureExtensions registers
        // PaymentsFunnelDimensionExtractor), not here: this shared-kernel extension must not reference a
        // specific module's event taxonomy.
        services.AddHeartbeatWorker<AnalyticsProjectionWorker>(
            "analytics-projection", AnalyticsProjectionWorker.ProjectionInterval);

        return services;
    }
}
