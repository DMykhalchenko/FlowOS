// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components;

/// <summary>The host-only registrations of the Components area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class ComponentsWebExtensions
{
    public static IServiceCollection AddComponentsWeb(this IServiceCollection services, IConfiguration configuration)
    {
        // #4016 — FlowAvatar's procedural nebula, cached process-wide. Singleton, not scoped: the render is a pure
        // function of the parameters in its key and the key carries no display name, so there is nothing per-circuit
        // about it and a per-circuit cache would miss on every first render of every visitor.
        services.AddSingleton<FlowOS.Web.Components.Shared.Nebula.FlowAvatarNebulaCache>();

        services.AddScoped<FlowOS.Web.Components.Shared.ICoverFocusClient, FlowOS.Web.Components.Shared.CoverFocusClient>();

        services.AddScoped<FlowOS.Web.Components.ShellGateState>();

        services.AddScoped<FlowOS.Web.Components.ShellSpaceNameState>();

        services.AddScoped<FlowOS.Web.Components.ShellDockState>();

        services.AddScoped<FlowOS.Web.Components.ShellActionsState>();

        services.AddScoped<FlowOS.Web.Components.LauncherMenuCache>();

        services.AddScoped<FlowOS.Web.Feed.IMenuReader, FlowOS.Web.Feed.MenuReader>();

        services.AddScoped<FlowOS.Web.Feed.MenuSearchReader>();
        services.AddScoped<FlowOS.Web.Feed.IMenuSearch>(sp => sp.GetRequiredService<FlowOS.Web.Feed.MenuSearchReader>());

        services.AddScoped<FlowOS.Web.Components.ShellNotices>();

        services.AddScoped<FlowOS.Web.Components.SheetHostState>();

        // The single answer to "which roles are in effect right now" (#2762) — a facet-scoped surface asks this,
        // never the raw claims. Scoped alongside the state it reads.
        services.AddScoped<FlowOS.Web.Components.ActiveFacetRoles>();

        // Serializes concurrent entity-picker loads on the per-circuit DbContext (#2015).
        services.AddScoped<FlowOS.Web.Components.Shared.EntityPickerLoadGate>();

        return services;
    }
}
