// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web;

/// <summary>The host-only registrations of the CircuitHandlers area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class CircuitHandlersWebExtensions
{
    public static IServiceCollection AddCircuitHandlersWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.LiveSignals.LiveSignalsCircuitHandler>();

        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Analytics.CheckoutConversionVisitorCaptureHandler>();

        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Booking.PublicBookingCircuitIpCaptureHandler>();

        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Geo.VisitorCityCaptureHandler>();

        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Integrations.AdVisitCaptureHandler>();

        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Embed.EmbedCultureCircuitHandler>();

        // #7239 — counts circuit open/close and connection down/up, and times the gap between the last two.
        services.AddScoped<
            Microsoft.AspNetCore.Components.Server.Circuits.CircuitHandler,
            FlowOS.Web.Observability.CircuitLifecycleHandler>();

        return services;
    }
}
