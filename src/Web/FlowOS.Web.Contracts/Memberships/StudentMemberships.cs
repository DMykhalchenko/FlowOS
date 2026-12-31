// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Web.Memberships;

/// <summary>
/// D52-X44 (#11629) — one of the student's own memberships, in the space that issued it. <see cref="IsCurrent"/>, <see cref="IsExpiring"/> and <see cref="HasLapsed"/> are the aggregate's answers for the studio's day
/// (not «Active» in the status column: expiry is derived from <see cref="ValidUntil"/>, never stored, and a reader must not recompute it, #8655); <see cref="IsFinished"/> is a term that is over or a count that is spent.
/// </summary>
public sealed record StudentMembershipView(
    Guid MembershipId,
    Guid TenantId,
    string SpaceName,
    string PlanName,
    int RemainingVisits,
    int TotalVisits,
    bool IsUnlimited,
    string Status,
    DateTimeOffset ValidFrom,
    DateTimeOffset ValidUntil,
    bool IsCurrent,
    bool IsExpiring,
    bool HasLapsed,
    bool NotStarted,
    bool IsPaused,
    bool IsFinished,
    // D52-X45 (#6274): where a student goes to use what the membership entitles to — the space's public schedule (/s/{slug}/classes).
    string SpaceSlug = "",
    // D52-X98 (#12978): the areas the plan covers, shown as «Діє на» in the detail panel.
    PlanScope Scope = PlanScopes.Default,
    // #13219 — the teacher of a teacher's membership; null for a space's.
    Guid? TeacherId = null,
    // The plan it was bought from, to buy it again; null when it was issued by hand, and for a teacher's (a teacher sells their own).
    Guid? PlanId = null,
    // DEC-451 (#13667) — a membership several people draw from, and whether this person owns (and pays for) it.
    bool IsShared = false,
    bool IsOwner = true);

/// <summary>One class a visit was written off for.</summary>
public sealed record MembershipVisitView(DateTimeOffset StartUtc, string Title);

/// <summary>The purchase of a membership: the day and the price it was sold for.</summary>
public sealed record MembershipPurchaseView(DateTimeOffset At, long PriceKopecks);

/// <summary>D52-X44 (#13219) — what the detail of one membership shows beyond its row: the classes it was spent on (newest first) and what it cost, when that is recorded.</summary>
public sealed record StudentMembershipDetail(IReadOnlyList<MembershipVisitView> Visits, MembershipPurchaseView? Purchase, SharedMembershipView? Shared = null)
{
    public static StudentMembershipDetail Empty { get; } = new([], null);
}

/// <summary>D52-X44 (#13219) — what a booked class says about the membership it is booked on: the visits left after it, and the term.</summary>
public sealed record BookedMembershipView(int LeftAfter, int Total, DateTimeOffset ValidUntil);

/// <summary>D52-X44 (#13219) — the memberships to remind about in «Потребує дії»: those about to end, unless the same plan was already bought again in that space.</summary>
public static class MembershipEnding
{
    public static IReadOnlyList<StudentMembershipView> Of(IReadOnlyList<StudentMembershipView> rows) =>
        [.. rows.Where(r => r.IsExpiring && r.IsOwner && !rows.Any(other => other.MembershipId != r.MembershipId && r.PlanId is not null && other.PlanId == r.PlanId
            && other.TenantId == r.TenantId && !other.IsFinished && !other.IsExpiring))];
}

/// <summary>
/// DEC-451 — one person of a shared membership as the OWNER sees them: how many visits they drew. <see cref="Last"/> (date and class) is filled only for the owner themself and for a child;
/// an adult's classes are never handed to the screen.
/// </summary>
public sealed record SharedMemberView(Guid ClientId, string Name, bool IsChild, bool IsOwner, int Visits, MembershipVisitView? Last);

/// <summary>DEC-451 — what a shared membership's panel adds. <see cref="Members"/> is empty for a member, who sees only their own visits; <see cref="TakesInvites"/> is the release of inviting.</summary>
public sealed record SharedMembershipView(bool IsOwner, int Seats, string OwnerName, IReadOnlyList<SharedMemberView> Members, bool AllowsChildren = false, bool TakesInvites = false);

public interface IStudentMembershipsClient
{
    /// <summary>DEC-451 — a link for one person into the person's own shared membership; returns the code.</summary>
    Task<string> CreateInviteAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>DEC-451 — the owner adds a child who has no account, by name only.</summary>
    Task AddChildAsync(PlatformActorId actorId, Guid membershipId, string name, CancellationToken cancellationToken);

    /// <summary>DEC-451 — the owner removes <paramref name="memberClientId"/>, or a member (null) leaves.</summary>
    Task RemoveMemberAsync(PlatformActorId actorId, Guid membershipId, Guid? memberClientId, CancellationToken cancellationToken);

    /// <summary>Every membership the person holds in any space, found through the CRM clients linked to their account. The ones that can be used today first.</summary>
    Task<IReadOnlyList<StudentMembershipView>> GetMineAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    /// <summary>The detail of one of the person's own memberships; empty for one that is not theirs.</summary>
    Task<StudentMembershipDetail> GetDetailAsync(PlatformActorId actorId, Guid membershipId, CancellationToken cancellationToken);

    /// <summary>For one of the person's own bookings of a class; null when it was not booked on a membership of theirs with counted visits.</summary>
    Task<BookedMembershipView?> GetBookedAsync(PlatformActorId actorId, Guid bookingId, Guid? tenantId, DateTimeOffset classStartUtc, CancellationToken cancellationToken);
}
