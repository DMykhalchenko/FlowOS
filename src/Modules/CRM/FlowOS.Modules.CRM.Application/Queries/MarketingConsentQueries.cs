// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

/// <summary>What a person takes with them about the news of the spaces (DEC-281 item 2, DEC-457): since when, which wording, through which door, whether they turned the switch on or left it on, and when they refused — one row per space that holds either.</summary>
public sealed record ExportMarketingConsentsQuery(PlatformActorId Person);

public sealed record ExportedMarketingConsent(
    TenantId TenantId,
    ClientId ClientId,
    DateTimeOffset? GivenAtUtc,
    int? Version,
    MarketingConsentChannel? Channel,
    MarketingConsentBasis? Basis,
    DateTimeOffset? RefusedAtUtc);

public sealed class ExportMarketingConsentsHandler
{
    private readonly IClientRepository _clients;

    public ExportMarketingConsentsHandler(IClientRepository clients) => _clients = clients;

    public async Task<IReadOnlyList<ExportedMarketingConsent>> HandleAsync(ExportMarketingConsentsQuery query, CancellationToken cancellationToken)
    {
        var clients = await _clients.GetByLinkedActorAcrossTenantsAsync(query.Person, cancellationToken).ConfigureAwait(false);

        return clients
            .Where(c => c.MarketingConsent is not null || c.MarketingRefusedAt is not null)
            .OrderBy(c => c.TenantId.Value)
            .ThenBy(c => c.Id.Value)
            .Select(c => new ExportedMarketingConsent(
                c.TenantId,
                c.Id,
                c.MarketingConsent?.GivenAtUtc,
                c.MarketingConsent?.Version,
                c.MarketingConsent?.Channel,
                c.MarketingConsent?.Basis,
                c.MarketingRefusedAt))
            .ToList();
    }
}
