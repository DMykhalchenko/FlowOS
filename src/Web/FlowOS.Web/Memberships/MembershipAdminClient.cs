// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Memberships;

// A row of the «Абонементи» cell (#2529): a membership with its client NAMED. The Memberships module owns
// a ClientId and never a name — CRM owns names — so the two reads are composed here, in the Web layer
// (#1904). A row that reads "client:8f3a… · 3 visits left" names nobody.
public sealed record TenantMembershipView(
    Guid MembershipId,
    Guid ClientId,
    string? ClientDisplayName,
    string PlanName,
    string Status,
    int RemainingVisits,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face.
    Guid? ClientActorId = null,
    // #6736 — RemainingVisits is 0 by construction for an unlimited membership, not «no visits left»; a sheet or row that
    // reads it as a count needs this to tell the two apart.
    bool IsUnlimited = false,
    // #8655 — the term is over for the studio's day. Expiry is derived from ValidUntil, never stored, so the
    // row's Status cannot say it.
    bool HasLapsed = false,
    // #8314 — the one «закінчується» rule (≤ 1 visit or ≤ 7 days, #7332), answered by the aggregate for the studio's day.
    bool IsExpiring = false,
    // #8314 — visits already taken, so the row can draw «використано N з M» (M = taken + left). Zero when the read did not load them.
    int ConsumedVisits = 0,
    // #10847 — the plan's pause allowance copied onto this membership (null = no rule) and the days already used, so the sheet can say «Пауза N з M днів».
    int? PauseDaysAllowed = null,
    int PauseDaysUsed = 0);

/// <summary>A gift of this space nobody has activated (D52-X39, #11551), with the buyer named from the space's own client record. No code: it opens the gift.</summary>
public sealed record TenantGiftView(Guid GiftId, string RecipientName, string? BuyerName, string PlanName, int VisitCount, bool IsUnlimited, DateTimeOffset ValidUntil);

/// <summary>A gift of this space whose money went back to the buyer (D52-X39d, #11551): the day it was paid and the day it was returned. No code, as above.</summary>
public sealed record TenantReturnedGiftView(Guid GiftId, string RecipientName, string? BuyerName, string PlanName, int VisitCount, bool IsUnlimited, DateTimeOffset PaidAt, DateTimeOffset ReturnedAt);

public interface IMembershipAdminClient
{
    // «Подарунки · не активовані» of the «Абонементи» cell, the one that ends soonest first.
    Task<IReadOnlyList<TenantGiftView>> GetUnactivatedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // «Подарунки · повернені» at the foot of the same cell: the last 90 days, the one returned last first.
    Task<IReadOnlyList<TenantReturnedGiftView>> GetReturnedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
    Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken cancellationToken, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null);
    Task<MembershipDto> UpdateMembershipAsync(TenantId tenantId, Guid membershipId, string planName, int visits, bool isUnlimited, DateTimeOffset validFrom, DateTimeOffset validUntil, CancellationToken cancellationToken);
    Task<MembershipDto> SuspendMembershipAsync(TenantId tenantId, Guid membershipId, string reasonCode, CancellationToken cancellationToken);
    Task<MembershipDto> ResumeMembershipAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
    Task<MembershipDto> ExtendMembershipAsync(TenantId tenantId, Guid membershipId, DateTimeOffset newValidUntil, CancellationToken cancellationToken);

    // The «Абонементи» cell's window (#2529): every membership whose validity ends in [from, to], any
    // status, with the client named.
    Task<IReadOnlyList<TenantMembershipView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #7332 (D15-S3) — the memberships about to run out, by the single rule (≤ 1 visit or ≤ 7 days), soonest first: the read behind the space's «Продовжити» action.
    Task<IReadOnlyList<MembershipDto>> GetExpiringAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #3731 — the sellable catalog (MembershipPlan), distinct from the memberships ISSUED from it above.
    // activeOnly=false is the admin catalog's own read: a withdrawn plan must stay visible to be edited or
    // re-activated, unlike the storefront's (#3739) active-only list.
    Task<IReadOnlyList<MembershipPlanDto>> GetPlansAsync(TenantId tenantId, bool activeOnly, CancellationToken cancellationToken);

    // #10946 — «N активних» per kind: the Active memberships issued or bought from it, not past `notBefore` (the studio's today as a day label). A kind with none is absent.
    Task<IReadOnlyDictionary<Guid, int>> GetActiveCountsByPlanAsync(TenantId tenantId, DateTimeOffset notBefore, CancellationToken cancellationToken);
    Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null);
    Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null);
    Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken cancellationToken);
}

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

    public Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken cancellationToken, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null)
        => InScopeAsync<CreateMembershipHandler, MembershipDto>(
            h => h.HandleAsync(new CreateMembershipCommand(tenantId, new MembershipClientId(clientId), planName, visits, validFrom, validUntil, isUnlimited, pauseDaysAllowed, firstVisitStartWithinDays, sourcePlanId), cancellationToken));

    public Task<MembershipDto> UpdateMembershipAsync(TenantId tenantId, Guid membershipId, string planName, int visits, bool isUnlimited, DateTimeOffset validFrom, DateTimeOffset validUntil, CancellationToken cancellationToken)
        => InScopeAsync<UpdateMembershipHandler, MembershipDto>(
            h => h.HandleAsync(new UpdateMembershipCommand(tenantId, new MembershipId(membershipId), planName, visits, isUnlimited, validFrom, validUntil), cancellationToken));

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

    public Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null)
        => InScopeAsync<CreateMembershipPlanHandler, MembershipPlanDto>(
            h => h.HandleAsync(new CreateMembershipPlanCommand(tenantId, name, visitCount, isUnlimited, validityDays, priceKopecks, scope, pauseDaysAllowed, firstVisitStartWithinDays, giftValidMonths, termsText), cancellationToken));

    public Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null)
        => InScopeAsync<UpdateMembershipPlanHandler, MembershipPlanDto>(
            h => h.HandleAsync(new UpdateMembershipPlanCommand(tenantId, new MembershipPlanId(planId), name, visitCount, isUnlimited, validityDays, priceKopecks, scope, pauseAllowance, firstVisitStart, giftOffer, terms), cancellationToken));

    public Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken cancellationToken)
        => InScopeAsync<SetMembershipPlanActiveHandler, MembershipPlanDto>(
            h => h.HandleAsync(new SetMembershipPlanActiveCommand(tenantId, new MembershipPlanId(planId), isActive), cancellationToken));
}
