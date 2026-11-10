// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Security;

namespace FlowOS.Web.ClassCatalogue;

internal static class ClassCatalogueEndpoints
{
    internal static IEndpointRouteBuilder MapClassCatalogueEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // The platform operator's read of what the catalogue would hold right now (#9976, visibility baseline §4.3: «the first
        // layer prints the real per-group counts before the constants are fixed»). Counts only — no class, teacher, space or
        // student — and read-only; the pages themselves arrive behind a release flag in a later layer.
        endpoints.MapGet("/api/platform/class-catalogue/supply", HandleAsync)
            .RequireAuthorization(AuthorizationPolicies.PlatformAdmin);
        return endpoints;
    }

    private static async Task<IResult> HandleAsync(IClassCatalogueClient catalogue, CancellationToken cancellationToken)
    {
        var supply = await catalogue.GetSupplyAsync(cancellationToken).ConfigureAwait(false);

        return Results.Ok(new
        {
            window = new { fromUtc = supply.FromUtc, toUtc = supply.ToUtc, days = ClassCatalogueThresholds.WindowDays },
            thresholds = new
            {
                indexableClasses = ClassCatalogueThresholds.IndexableClasses,
                indexableTeachers = ClassCatalogueThresholds.IndexableTeachers,
                keepClasses = ClassCatalogueThresholds.KeepClasses,
                keepTeachers = ClassCatalogueThresholds.KeepTeachers,
            },
            classesConsidered = supply.ClassesConsidered,
            classesPlaced = supply.ClassesConsidered - supply.NotPlaced,
            notPlaced = supply.NotPlaced,
            notPlacedByReason = supply.NotPlacedByReason,
            unknownLocalities = supply.UnknownLocalities,
            pages = supply.Pages.Select(p => new
            {
                path = p.Group is null ? $"/classes/{p.City}" : $"/classes/{p.City}/{p.Group}",
                classes = p.Classes,
                teachers = p.Teachers,
                state = p.State.ToString(),
            }),
        });
    }
}
