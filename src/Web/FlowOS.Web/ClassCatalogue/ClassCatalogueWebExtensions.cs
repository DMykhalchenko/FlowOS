// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.ClassCatalogue;

/// <summary>The host-only registrations of the ClassCatalogue area, moved out of Program.cs (#11377, docs/architecture/web-composition-root.md).</summary>
public static class ClassCatalogueWebExtensions
{
    public static IServiceCollection AddClassCatalogueWeb(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueClient, FlowOS.Web.ClassCatalogue.ClassCatalogueClient>();

        services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueLinks, FlowOS.Web.ClassCatalogue.ClassCatalogueLinks>();

        services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCataloguePeers, FlowOS.Web.ClassCatalogue.ClassCataloguePeersReader>();

        services.AddSingleton<FlowOS.Web.ClassCatalogue.IClassCatalogueIndexMemory, FlowOS.Web.ClassCatalogue.ClassCatalogueIndexMemory>();

        services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueResolver, FlowOS.Web.ClassCatalogue.ClassCatalogueResolver>();

        services.AddScoped<FlowOS.Web.ClassCatalogue.IClassCatalogueReader, FlowOS.Web.ClassCatalogue.ClassCatalogueReader>();

        return services;
    }
}
