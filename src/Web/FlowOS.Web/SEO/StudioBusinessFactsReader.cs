// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.SEO;

// The server read behind StudioBusinessFacts: it stays in the host, the record is a contract (#11831).
internal static class StudioBusinessFactsReader
{
    /// <summary>Reads what the facts need from the caller's own scope (ADR-0014): the disciplines the space teaches, and the catalogue that says which direction each is in.</summary>
    public static async Task<StudioBusinessFacts> ReadAsync(IServiceProvider scope, Tenant tenant, CancellationToken cancellationToken)
    {
        var taught = await scope.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenant.Id, cancellationToken).ConfigureAwait(false);
        var conditions = await scope.GetRequiredService<GetPlaceConditionsHandler>()
            .HandleAsync(new GetPlaceConditionsQuery(tenant.Id, System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName), cancellationToken).ConfigureAwait(false);
        return StudioBusinessFacts.From(tenant, taught, scope.GetRequiredService<ICatalogueReader>(), scope.GetService<ICityReference>(), AmenityFeatureFact.From(conditions));
    }
}
