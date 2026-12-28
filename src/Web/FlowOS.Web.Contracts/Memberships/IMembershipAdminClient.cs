// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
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

/// <summary>One person on a shared membership as the space reads it: how many visits they drew (DEC-451).</summary>
public sealed record SpaceMemberRow(Guid ClientId, string Name, bool IsOwner, bool IsChild, int Visits);

/// <summary>The people of a shared membership; the owner is the first and takes one of the seats.</summary>
public sealed record SpaceMembershipMembers(int Seats, IReadOnlyList<SpaceMemberRow> Members);

public interface IMembershipAdminClient
{
    // #13667 — null when the membership is not the space's, is not shared, or the release flag is off.
    Task<SpaceMembershipMembers?> GetMembersAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
    Task AddMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken);
    Task RemoveMemberAsync(TenantId tenantId, Guid membershipId, Guid clientId, CancellationToken cancellationToken);

    // «Подарунки · не активовані» of the «Абонементи» cell, the one that ends soonest first.
    Task<IReadOnlyList<TenantGiftView>> GetUnactivatedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // «Подарунки · повернені» at the foot of the same cell: the last 90 days, the one returned last first.
    Task<IReadOnlyList<TenantReturnedGiftView>> GetReturnedGiftsAsync(TenantId tenantId, CancellationToken cancellationToken);

    Task<PagedResult<MembershipDto>> GetClientMembershipsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken);
    Task<MembershipEditDto?> GetMembershipForEditAsync(TenantId tenantId, Guid membershipId, CancellationToken cancellationToken);
    Task<MembershipDto> CreateMembershipAsync(TenantId tenantId, Guid clientId, string planName, int visits, DateTimeOffset validFrom, DateTimeOffset validUntil, bool isUnlimited, CancellationToken cancellationToken, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, Guid? sourcePlanId = null, int seats = 1, bool allowsChildren = false);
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
    Task<MembershipPlanDto> CreatePlanAsync(TenantId tenantId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, int? pauseDaysAllowed = null, int? firstVisitStartWithinDays = null, int? giftValidMonths = null, string? termsText = null, int seats = 1, bool allowsChildren = false);
    Task<MembershipPlanDto> UpdatePlanAsync(TenantId tenantId, Guid planId, string name, int visitCount, bool isUnlimited, int validityDays, long priceKopecks, CancellationToken cancellationToken, PlanScope scope = PlanScopes.Default, PlanPauseAllowanceEdit? pauseAllowance = null, PlanFirstVisitStartEdit? firstVisitStart = null, PlanGiftOfferEdit? giftOffer = null, PlanTermsEdit? terms = null, PlanSharingEdit? sharing = null);
    Task<MembershipPlanDto> SetPlanActiveAsync(TenantId tenantId, Guid planId, bool isActive, CancellationToken cancellationToken);
}
