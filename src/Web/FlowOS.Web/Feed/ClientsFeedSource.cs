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
    private readonly IClientMembershipsClient _memberships;
    private readonly IClientAwaitingPaymentClient _awaiting;
    private readonly TimeProvider _time;
    private readonly ILogger<ClientsFeedSource> _logger;

    public ClientsFeedSource(
        ICrmAdminClient crm, IStringLocalizer<PublicResource> localizer, IPersonAvatarClient personAvatar,
        IClientVisitsClient visits, IClientMembershipsClient memberships, IClientAwaitingPaymentClient awaiting, TimeProvider time, ILogger<ClientsFeedSource> logger)
    {
        _crm = crm;
        _localizer = localizer;
        _personAvatar = personAvatar;
        _visits = visits;
        _memberships = memberships;
        _awaiting = awaiting;
        _time = time;
        _logger = logger;
    }

    // #8286 step 5 — the sub-tabs of «Учні» count the WHOLE roster («Ходять 64 · Нові 9 · Зникли 5 · Усі 142»), so the
    // cell no longer reads a window of joiners: the window the feed asks for is ignored, and every client of the
    // space is read once. The page narrows by sub-tab; a deactivated or blocked client is a row under «Усі» and
    // carries its state, as it always did.
    public async Task<IReadOnlyList<IEventFeedItem>> GetAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var now = _time.GetUtcNow();
        var clients = await _crm
            .GetJoinedInWindowAsync(tenantId, DateTimeOffset.UnixEpoch, now.AddDays(1), cancellationToken).ConfigureAwait(false);

        // #5698 — `Client.Erase` nulls LinkedActorId along with the name/contact fields, so an erased
        // client already falls out of this filter on its own; no separate IsErased check is needed here.
        var faces = await _personAvatar
            .GetManyAsync(
                [.. clients.Where(c => c.LinkedActorId.HasValue).Select(c => new PlatformActorId(c.LinkedActorId!.Value)).Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        var visits = await GetVisitsAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);
        var memberships = await GetMembershipsAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);
        var awaiting = await GetAwaitingAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);

        return clients
            .Select(c => (IEventFeedItem)new ClientFeedItem(
                c, DisplayName(c), ContextLine(c),
                c.LinkedActorId is { } actorId && faces.TryGetValue(actorId, out var face) ? face : null,
                SummaryOf(visits, c.Id), ClientSegments.Of(SummaryOf(visits, c.Id), now),
                memberships.TryGetValue(c.Id, out var membership) ? membership : null,
                c.RelationshipStartedAt >= now - ClientSegments.Threshold,
                awaiting.TryGetValue(c.Id, out var owes) ? owes : null))
            .ToList();
    }

    private static ClientVisitSummary? SummaryOf(IReadOnlyDictionary<Guid, ClientVisitSummary> visits, Guid clientId) =>
        visits.TryGetValue(clientId, out var summary) ? summary : null;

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

    // The same safety net as the visits: a failed membership read drops the membership line and the state word, never the people.
    private async Task<IReadOnlyDictionary<Guid, ClientMembershipSummary>> GetMembershipsAsync(
        TenantId tenantId, IReadOnlyList<Modules.CRM.Application.Queries.ClientDto> clients, CancellationToken cancellationToken)
    {
        try
        {
            return await _memberships.GetSummariesAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The memberships of the clients of tenant {TenantId} could not be read; the list is drawn without them", tenantId);
            return new Dictionary<Guid, ClientMembershipSummary>();
        }
    }

    // The same safety net: a failed payments read drops «чекає N ₴», never the people — and never invents a sum.
    private async Task<IReadOnlyDictionary<Guid, ClientAwaitingPayment>> GetAwaitingAsync(
        TenantId tenantId, IReadOnlyList<Modules.CRM.Application.Queries.ClientDto> clients, CancellationToken cancellationToken)
    {
        try
        {
            return await _awaiting.GetAsync(tenantId, clients, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "What the clients of tenant {TenantId} still owe could not be read; the list is drawn without it", tenantId);
            return new Dictionary<Guid, ClientAwaitingPayment>();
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
