// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Observability;

public static class HealthEndpoints
{
    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        app.MapHealthChecks("/health/live", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Live });
        app.MapHealthChecks("/health/ready", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Ready });
        app.MapHealthChecks("/health/deep", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Deep });
        app.MapHealthChecks("/health/migrations", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Migrations, ResponseWriter = FlowOS.Web.Observability.HealthCheckFilters.WriteMigrationsResponseAsync });

        return app;
    }
}
