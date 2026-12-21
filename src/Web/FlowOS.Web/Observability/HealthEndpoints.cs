// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Observability;

public static class HealthEndpoints
{
    public static WebApplication MapHealthEndpoints(this WebApplication app)
    {
        // The two probes a container runtime and a balancer hit every few seconds answer from the routing step: ShortCircuit
        // skips the middleware after it (authentication, tenant, rate limit, the correlation id and the request log), which
        // neither probe uses. /health/deep and /health/migrations keep the full pipeline - an operator reads those.
        app.MapHealthChecks("/health/live", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Live }).ShortCircuit();
        app.MapHealthChecks("/health/ready", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Ready }).ShortCircuit();
        app.MapHealthChecks("/health/deep", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Deep });
        app.MapHealthChecks("/health/migrations", new() { Predicate = FlowOS.Web.Observability.HealthCheckFilters.Migrations, ResponseWriter = FlowOS.Web.Observability.HealthCheckFilters.WriteMigrationsResponseAsync });

        return app;
    }
}
