// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Localization;
using FlowOS.Web.SEO;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Presentation;

/// <summary>#7632 (D52-X54) — what the owner's A5 poster prints about their space.</summary>
public interface IPosterClient
{
    /// <summary>Null when the space is not found or has no public slug yet: there is nothing for the code to lead to.</summary>
    Task<PosterSheetModel?> GetAsync(TenantId tenantId, CancellationToken cancellationToken);
}

// ADR-0014: every operation resolves what it needs from a FRESH child scope, so the page never shares a DbContext with the shell.
public sealed class PosterClient : IPosterClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PosterClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PosterSheetModel?> GetAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>()
            .FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (tenant is null || string.IsNullOrWhiteSpace(tenant.Slug))
            return null;

        // The same facts and display names the public page /s/{slug} titles itself with (#10315), so the poster and the page agree.
        var facts = await StudioBusinessFactsReader.ReadAsync(scope.ServiceProvider, tenant, cancellationToken).ConfigureAwait(false);
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
        var directions = (facts.Disciplines ?? []).Select(d => DisciplineDisplayName.Resolve(d, taxonomy));
        var place = PublicMetaDescriptions.CityWithDistrict(tenant.AddressLocality, facts.District);

        return new PosterSheetModel(tenant.Name, tenant.LogoRef, tenant.Slug, PosterSheetText.Line(directions, place));
    }
}
