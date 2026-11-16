// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Application.Queries;

// DEC-281 item 2 — «checked before every mailing of the space»: a mailing hands this the clients it would write to and sends only to the ids that come back. An erased or blocked client never comes back,
// and neither does one with no consent (the default). The one gate every mailing of a space goes through; nothing else may decide who gets «Новини простору».
public sealed record FilterMarketingRecipientsQuery(TenantId TenantId, IReadOnlyCollection<ClientId> Candidates);

public sealed class FilterMarketingRecipientsHandler
{
    private readonly IClientRepository _clients;

    public FilterMarketingRecipientsHandler(IClientRepository clients) => _clients = clients;

    public async Task<IReadOnlyList<ClientId>> HandleAsync(FilterMarketingRecipientsQuery query, CancellationToken cancellationToken)
    {
        if (query.Candidates.Count == 0)
            return [];

        var clients = await _clients.GetByIdsAsync(query.TenantId, query.Candidates, cancellationToken).ConfigureAwait(false);
        return clients
            .Where(c => c.MarketingConsent is not null && !c.IsErased && c.Status != ClientStatus.Blocked)
            .Select(c => c.Id)
            .ToList();
    }
}

/// <summary>What a person takes with them about the news of the spaces they agreed to hear from (DEC-281 item 2): when, which wording, through which door — one row per space that holds a consent.</summary>
public sealed record ExportMarketingConsentsQuery(PlatformActorId Person);

public sealed record ExportedMarketingConsent(TenantId TenantId, ClientId ClientId, DateTimeOffset GivenAtUtc, int Version, MarketingConsentChannel Channel);

public sealed class ExportMarketingConsentsHandler
{
    private readonly IClientRepository _clients;

    public ExportMarketingConsentsHandler(IClientRepository clients) => _clients = clients;

    public async Task<IReadOnlyList<ExportedMarketingConsent>> HandleAsync(ExportMarketingConsentsQuery query, CancellationToken cancellationToken)
    {
        var clients = await _clients.GetByLinkedActorAcrossTenantsAsync(query.Person, cancellationToken).ConfigureAwait(false);

        return clients
            .Where(c => c.MarketingConsent is not null)
            .OrderBy(c => c.TenantId.Value)
            .ThenBy(c => c.Id.Value)
            .Select(c => new ExportedMarketingConsent(c.TenantId, c.Id, c.MarketingConsent!.GivenAtUtc, c.MarketingConsent.Version, c.MarketingConsent.Channel))
            .ToList();
    }
}
