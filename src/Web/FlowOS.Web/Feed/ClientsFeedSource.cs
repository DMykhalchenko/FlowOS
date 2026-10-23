// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Feed;

// «Клієнти» (#2540, epic #2473) — the thirteenth and last fold, and the one that could not be done until
// the domain grew a clock.
//
// The retired /admin/crm screen showed NOTHING until you typed a search: to ask who your clients were, you
// had to already know one. That is the «Load» smell at its purest — a roster you interrogate instead of
// read. It stayed that way not out of neglect but because the aggregate gave it nothing else to be: a
// Client had no time at all, so there was no axis to lay a feed on (#2540's own analysis).
//
// `RelationshipStartedAt` (#2542) is that axis, and the cell it makes possible answers the studio's real
// question — WHO JOINED, AND WHEN. The window is what keeps it honest at the scale page-canon §6 names
// itself ("thousands of CRM clients"): the cell asks for the people whose relationship began in the span
// you are looking at, never for all of them at once.
internal sealed class ClientsFeedSource
{
    private readonly ICrmAdminClient _crm;
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IClientVisitsClient _visits;
    private readonly ILogger<ClientsFeedSource> _logger;

    public ClientsFeedSource(
        ICrmAdminClient crm, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar,
        IClientVisitsClient visits, ILogger<ClientsFeedSource> logger)
    {
        _crm = crm;
        _localizer = localizer;
        _personAvatar = personAvatar;
        _visits = visits;
        _logger = logger;
    }

    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken, bool activeOnly = false)
    {
        var joined = await _crm
            .GetJoinedInWindowAsync(tenantId, from, to, cancellationToken).ConfigureAwait(false);

        // #6596 — filtered after the window's one bounded read (see the feed spec, «Клієнти»): a year of a
        // studio's clients is small next to what the read already returns, and the read's signature stays
        // one for every implementer. ClientDto.Status is the enum's ToString(), like the row's context line.
        var clients = activeOnly
            ? [.. joined.Where(c => c.Status == nameof(FlowOS.Modules.CRM.Domain.ValueObjects.ClientStatus.Active))]
            : joined;

        // #5698 — `Client.Erase` nulls LinkedActorId along with the name/contact fields, so an erased
        // client already falls out of this filter on its own; no separate IsErased check is needed here.
        var faces = await _personAvatar
            .GetManyAsync(
                [.. clients.Where(c => c.LinkedActorId.HasValue).Select(c => new PlatformActorId(c.LinkedActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        var visits = await GetVisitsAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);

        return clients
            .Select(c => (IEventFeedItem)new ClientFeedItem(
                c, DisplayName(c), ContextLine(c),
                c.LinkedActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null,
                visits.TryGetValue(c.Id, out var summary) ? summary : null))
            .ToList();
    }

    // #8286 — the visits are decoration on a roster that is already read. The cell's own safety net turns ANY
    // exception into an EMPTY cell, which here would read as «no clients» — the same calm wrong answer #2168 found —
    // so a failed attendance read drops only the visit columns and says why in the log; the people stay.
    private async Task<IReadOnlyDictionary<Guid, ClientVisitSummary>> GetVisitsAsync(
        TenantId tenantId, IReadOnlyList<Modules.CRM.Application.Queries.ClientDto> clients, CancellationToken cancellationToken)
    {
        try
        {
            return await _visits.GetSummariesAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The visits of the clients of tenant {TenantId} could not be read; the list is drawn without them", tenantId);
            return new Dictionary<Guid, ClientVisitSummary>();
        }
    }

    // An erased client (GDPR) keeps its row — the relationship existed, and the fact that it did is not
    // erased by erasing the person's data. The name is not this layer's secret to keep: `Client.Erase`
    // already overwrote it in the aggregate, so what arrives here is literally "[erased] [erased]". This
    // renders that fact as a sentence a human reads rather than as a placeholder that leaked out of a
    // database. The retired screen listed erased clients too — the cell hides nothing the roster showed.
    private string DisplayName(Modules.CRM.Application.Queries.ClientDto c)
    {
        if (c.IsErased)
            return _localizer["Clients.Erased"].Value;

        var name = $"{c.FirstName} {c.LastName}".Trim();
        return string.IsNullOrWhiteSpace(name) ? c.Email ?? c.Phone ?? string.Empty : name;
    }

    private string ContextLine(Modules.CRM.Application.Queries.ClientDto c)
    {
        var status = _localizer[$"ClientStatus.{c.Status}"];
        return status.ResourceNotFound ? c.Status : status.Value;
    }
}
