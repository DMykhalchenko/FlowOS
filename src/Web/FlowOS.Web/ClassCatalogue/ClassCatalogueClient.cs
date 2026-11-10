// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;

namespace FlowOS.Web.ClassCatalogue;

public interface IClassCatalogueClient
{
    /// <summary>The pages the catalogue would have right now, and what it could not place (#9976, visibility baseline §4.2 and §4.3).</summary>
    Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The Web-layer client of the class catalogue (ADR-0014): one fresh scope per operation, composing two module reads that do not
/// know each other — the listable places (Platform, through the single listability rule) and the open public slots of the next
/// fourteen days (Scheduling, with a teacher hidden from the catalogue already dropped, DEC-139 item 4 and §8: an unready
/// projection returns nothing, so the catalogue shows nothing rather than a hidden person).
/// </summary>
internal sealed class ClassCatalogueClient(
    IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<ClassCatalogueClient> logger) : IClassCatalogueClient
{
    public async Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var from = clock.GetUtcNow();
        var to = from.AddDays(ClassCatalogueThresholds.WindowDays);

        var places = await sp.GetRequiredService<IPublicStudioDirectoryClient>().GetAllListablePlacesAsync(cancellationToken).ConfigureAwait(false);
        var slots = await sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, HideLevel: HidingLevels.Catalogue), cancellationToken)
            .ConfigureAwait(false);

        var supply = ClassCatalogueSupplyBuilder.Build(
            from, to, slots,
            places.ToDictionary(p => p.TenantId.Value),
            sp.GetRequiredService<ICityReference>(),
            sp.GetRequiredService<ICatalogueReader>(),
            sp.GetRequiredService<IDisciplineTaxonomyReader>());

        // A locality with no entry has no page and is logged, never transliterated on the fly (§4.1). One line per read, names only.
        if (supply.UnknownLocalities.Count > 0)
            logger.LogInformation("Class catalogue: {Count} listable localities are not in the city list: {Localities}", supply.UnknownLocalities.Count, string.Join(" | ", supply.UnknownLocalities));

        return supply;
    }
}
