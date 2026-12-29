// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

// Each operation resolves its handler from a fresh DI child scope instead of constructor-injecting it, so
// overlapping calls from a page and its children never share (and race on) the one circuit-scoped
// DbContext — the hazard behind #2453. See ADR-0014, #2454. Migrated as part of the «Абонементи» fold.
public sealed class MembershipAdminClient : IMembershipAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public MembershipAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    private async Task<TResult> InScopeAsync<THandler, TResult>(Func<THandler, Task<TResult>> run)
        where THandler : notnull
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await run(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
    }

    public async Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        return await sp.GetRequiredService<GetClientMembershipsQueryHandler>().HandleAsync(
            new GetClientMembershipsQuery(
                tenantId, new MembershipClientId(clientId), PageRequest.Of(page, pageSize), StudioToday(sp)),
            cancellationToken).ConfigureAwait(false);
    }

    // The studio's calendar day, not UtcNow.Date (#3066): whether a membership is past its term is a question
    // about a day, and UTC is the wrong day for three hours every Kyiv evening.
    private static DateOnly StudioToday(IServiceProvider sp) =>
        DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);

    public Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
        => InScopeAsync<GetMembershipForEditHandler, MembershipEditDto?>(
            h => h.HandleAsync(new GetMembershipForEditQuery(tenantId, new MembershipId(membershipId)), cancellationToken));

    public Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken cancellationToken, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null, int seats = 1, bool allowsChildren = false)
        => InScopeAsync<CreateMembershipHandler, MembershipDto>(
            h => h.HandleAsync(new CreateMembershipCommand(tenantId, new MembershipClientId(clientId), planName, visits, validFrom, validUntil, isUnlimited, pauseDaysAllowed, firstVisitStartWithinDays, sourcePlanId, seats, allowsChildren), cancellationToken));

    public Task<MembershipDto> UpdateMembershipAsync(TenantId tenantId, Guid membershipId, string planName, int visits, bool isUnlimited, DateTimeOffset validFrom, DateTimeOffset validUntil, CancellationToken cancellationToken)
        => InScopeAsync<UpdateMembershipHandler, MembershipDto>(
            h => h.HandleAsync(new UpdateMembershipCommand(tenantId, new MembershipId(membershipId), planName, visits, isUnlimited, validFrom, validUntil), cancellationToken));

    public async Task<SpaceMembershipMembers?> GetMembersAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (!sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.MembershipsShared))
            return null;

        var membership = await sp.GetRequiredService<IMembershipRepository>().FindAsync(new MembershipId(membershipId), tenantId, cancellationToken).ConfigureAwait(false);
        if (membership is null || !membership.IsShared)
            return null;

        var clients = sp.GetRequiredService<IClientRepository>();
        var rows = new List<SpaceMemberRow>();
        foreach (var (id, isChild) in membership.Members.OrderBy(m => m.AddedAt).Select(m => (m.ClientId, m.IsChild)).Prepend((membership.ClientId, false)))
        {
            var client = await clients.FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(id.Value), tenantId, cancellationToken).ConfigureAwait(false);
            var drawn = membership.ConsumedVisits.Count(v => (v.MemberClientId ?? membership.ClientId.Value) == id.Value);
            rows.Add(new SpaceMemberRow(id.Value, client is null ? string.Empty : $"{client.FirstName} {client.LastName}".Trim(), id == membership.ClientId, isChild, drawn));
        }

        return new SpaceMembershipMembers(membership.Seats, rows);
    }

    public async Task AddMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (!sp.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.MembershipsShared))
            throw new InvalidOperationException("membership.not_shared");

        // Only the space's own client: an id from another space answers as if there were no such client.
        _ = await sp.GetRequiredService<IClientRepository>().FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(clientId), tenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("crm.client_not_found");

        await sp.GetRequiredService<AddMembershipMemberHandler>()
            .HandleAsync(new AddMembershipMemberCommand(tenantId, new MembershipId(membershipId), new MembershipClientId(clientId)), cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RemoveMembershipMemberHandler>()
            .HandleAsync(new RemoveMembershipMemberCommand(tenantId, new MembershipId(membershipId), new MembershipClientId(clientId), ByClientId: null), cancellationToken)
            .ConfigureAwait(false);
    }

    // The studio's day goes in so a membership with a pause allowance (DEC-418) counts the pause in the studio's days (#3066).
    public async Task<MembershipDto> SuspendMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<SuspendMembershipHandler>().HandleAsync(
            new SuspendMembershipCommand(tenantId, new MembershipId(membershipId), reasonCode, StudioToday(sp)), cancellationToken).ConfigureAwait(false);
    }

    public async Task<MembershipDto> ResumeMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<ResumeMembershipHandler>().HandleAsync(
            new ResumeMembershipCommand(tenantId, new MembershipId(membershipId), StudioToday(sp)), cancellationToken).ConfigureAwait(false);
    }

    public Task<MembershipDto> ExtendMembershipAsync(TenantId tenantId, Guid membershipId, DateTimeOffset newValidUntil, CancellationToken cancellationToken)
        => InScopeAsync<ExtendMembershipHandler, MembershipDto>(
            h => h.HandleAsync(new ExtendMembershipCommand(tenantId, new MembershipId(membershipId), newValidUntil), cancellationToken));

    public async Task<IReadOnlyList<MembershipDto>> GetExpiringAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider
            .GetRequiredService<GetExpiringMembershipsQueryHandler>()
            .HandleAsync(new GetExpiringMembershipsQuery(tenantId, StudioToday(scope.ServiceProvider)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TenantMembershipView>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var memberships = await scope.ServiceProvider
            .GetRequiredService<GetTenantMembershipsInWindowQueryHandler>()
            .HandleAsync(new GetTenantMembershipsInWindowQuery(tenantId, from, to, StudioToday(scope.ServiceProvider)), cancellationToken)
            .ConfigureAwait(false);

        if (memberships.Count == 0) return [];

        // One CRM read for the whole window — never one per row.
        var clients = await scope.ServiceProvider
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [.. memberships.Select(m => m.ClientId).Distinct()]), cancellationToken)
            .ConfigureAwait(false);

        var namesById = clients.ToDictionary(c => c.Id, c => $"{c.FirstName} {c.LastName}".Trim());
        var actorIdsById = clients.ToDictionary(c => c.Id, c => c.LinkedActorId);

        return memberships
            .Select(m => new TenantMembershipView(
                m.Id, m.ClientId, namesById.GetValueOrDefault(m.ClientId),
                m.PlanName, m.Status, m.RemainingVisits, m.ValidFrom, m.ValidUntil,
                actorIdsById.GetValueOrDefault(m.ClientId), m.IsUnlimited, m.HasLapsed == true, m.IsExpiring == true, m.ConsumedVisits ?? 0, m.PauseDaysAllowed, m.PauseDaysUsed))
            .ToList();
    }

    public async Task<IReadOnlyList<TenantGiftView>> GetUnactivatedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var gifts = await scope.ServiceProvider
            .GetRequiredService<GetUnactivatedGiftsQueryHandler>()
            .HandleAsync(new GetUnactivatedGiftsQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);

        if (gifts.Count == 0) return [];

        var namesById = await ReadBuyerNamesAsync(scope.ServiceProvider, tenantId, gifts.Select(g => g.BuyerClientId), cancellationToken).ConfigureAwait(false);

        return gifts
            .Select(g => new TenantGiftView(g.GiftId, g.RecipientName, namesById.GetValueOrDefault(g.BuyerClientId), g.PlanName, g.VisitCount, g.IsUnlimited, g.ValidUntil))
            .ToList();
    }

    public async Task<IReadOnlyList<TenantReturnedGiftView>> GetReturnedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var gifts = await scope.ServiceProvider
            .GetRequiredService<GetReturnedGiftsQueryHandler>()
            .HandleAsync(new GetReturnedGiftsQuery(tenantId), cancellationToken)
            .ConfigureAwait(false);

        if (gifts.Count == 0) return [];

        var namesById = await ReadBuyerNamesAsync(scope.ServiceProvider, tenantId, gifts.Select(g => g.BuyerClientId), cancellationToken).ConfigureAwait(false);

        return gifts
            .Select(g => new TenantReturnedGiftView(g.GiftId, g.RecipientName, namesById.GetValueOrDefault(g.BuyerClientId), g.PlanName, g.VisitCount, g.IsUnlimited, g.PaidAt, g.ReturnedAt))
            .ToList();
    }

    // The buyer of a gift is named from the space's own client record. An erased record has no name to give (#12080): its row reads as an unknown client, never «[erased] [erased]».
    private static async Task<IReadOnlyDictionary<Guid, string>> ReadBuyerNamesAsync(IServiceProvider services, TenantId tenantId, IEnumerable<Guid> clientIds, CancellationToken cancellationToken)
    {
        var buyers = await services
            .GetRequiredService<GetClientsByIdsQueryHandler>()
            .HandleAsync(new GetClientsByIdsQuery(tenantId, [.. clientIds.Distinct()]), cancellationToken)
            .ConfigureAwait(false);
        return buyers.Where(b => !b.IsErased).ToDictionary(b => b.Id, b => $"{b.FirstName} {b.LastName}".Trim());
    }

    public Task<IReadOnlyList<MembershipPlanDto>> GetPlansAsync(TenantId tenantId, bool activeOnly, CancellationToken cancellationToken)
        => InScopeAsync<GetMembershipPlansHandler, IReadOnlyList<MembershipPlanDto>>(
            h => h.HandleAsync(new GetMembershipPlansQuery(tenantId, activeOnly), cancellationToken));

    public Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsByPlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken)
        => InScopeAsync<GetActiveMembershipCountsByPlanHandler, IReadOnlyDictionary<Guid, int>>(
            h => h.HandleAsync(new GetActiveMembershipCountsByPlanQuery(tenantId, notBefore), cancellationToken));

    public Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null, int seats = 1, bool allowsChildren = false)
        => InScopeAsync<CreateMembershipPlanHandler, MembershipPlanDto>(
            h => h.HandleAsync(new CreateMembershipPlanCommand(tenantId, name, visitCount, isUnlimited, validityDays, priceKopecks, scope, pauseDaysAllowed, firstVisitStartWithinDays, giftValidMonths, termsText, seats, allowsChildren), cancellationToken));

    public Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null, PlanSharingEdit? sharing = null)
        => InScopeAsync<UpdateMembershipPlanHandler, MembershipPlanDto>(
            h => h.HandleAsync(new UpdateMembershipPlanCommand(tenantId, new MembershipPlanId(planId), name, visitCount, isUnlimited, validityDays, priceKopecks, scope, pauseAllowance, firstVisitStart, giftOffer, terms, sharing), cancellationToken));

    public Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken cancellationToken)
        => InScopeAsync<SetMembershipPlanActiveHandler, MembershipPlanDto>(
            h => h.HandleAsync(new SetMembershipPlanActiveCommand(tenantId, new MembershipPlanId(planId), isActive), cancellationToken));
}
