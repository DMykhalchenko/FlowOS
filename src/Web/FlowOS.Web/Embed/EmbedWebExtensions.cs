// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Embed;

/// <summary>The host-only registrations of the Embed area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class EmbedWebExtensions
{
    public static IServiceCollection AddEmbedWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // ADR-0024 §3 — the one resolver SecurityHeadersMiddleware asks before it lets a studio's site frame the widget.
        services.AddSingleton<FlowOS.Web.Embed.IEmbedFrameAncestors, FlowOS.Web.Embed.EmbedFrameAncestors>();

        // #7250 — the framed booking page's language inside its circuit (ADR-0024 §6); inert for every other page.
        services.AddScoped<FlowOS.Web.Embed.EmbedCircuitCulture>();

        services.AddScoped<FlowOS.Web.Embed.IBookingWidgetClient, FlowOS.Web.Embed.BookingWidgetClient>();

        services.AddScoped<FlowOS.Web.Embed.IWidgetBookingClient, FlowOS.Web.Embed.WidgetBookingClient>();

        return services;
    }
}
