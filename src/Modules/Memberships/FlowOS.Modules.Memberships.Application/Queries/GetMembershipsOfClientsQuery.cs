// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

/// <summary>
/// D52-X44 (#11629) — a student's own memberships across every space. <paramref name="Actor"/> is the person; <paramref name="ClientIds"/> are their CRM client records, one per space (the caller resolves them
/// from the account: CRM is not this module's to read, and binds <paramref name="Actor"/> to the signed-in account), and <paramref name="StudioToday"/> is the day the validity flags are answered for. Self-service only: never called with the clients of somebody else.
/// </summary>
public sealed record GetMembershipsOfClientsQuery(PlatformActorId Actor, IReadOnlyCollection<MembershipClientId> ClientIds, DateOnly StudioToday);

/// <summary>
/// One membership with the space it belongs to. <see cref="TotalVisits"/> is what the membership was issued with — what is left plus what was drawn — so a row can say «5 з 8»; a membership has no stored total.
/// <see cref="IsFinished"/> is a term that is over or a count that is spent; a membership that has not begun, or is paused, is not finished (the boards of D52-X44 have no group for either).
/// </summary>
public sealed record StudentMembershipRowDto(Guid TenantId, MembershipDto Membership, int TotalVisits, bool NotStarted, bool IsPaused, bool IsFinished, bool IsEnding, Guid? SourcePlanId, bool IsShared = false, bool IsOwner = true);

public sealed class GetMembershipsOfClientsQueryHandler
{
    private readonly IMembershipRepository _repository;

    public GetMembershipsOfClientsQueryHandler(IMembershipRepository repository) => _repository = repository;

    /// <summary>What is still the person's first: the ones that can be used today, the one that ends soonest first, then the ones not begun or paused; then the finished, the one that ended last first.</summary>
    public async Task<IReadOnlyList<StudentMembershipRowDto>> HandleAsync(GetMembershipsOfClientsQuery query, CancellationToken cancellationToken)
    {
        var memberships = await _repository.GetByClientsAcrossTenantsAsync(query.ClientIds, cancellationToken).ConfigureAwait(false);

        var shared = await _repository.GetSharedAcrossTenantsAsync(query.ClientIds, cancellationToken).ConfigureAwait(false);

        var rows = memberships.Concat(shared)
            .Select(m => new StudentMembershipRowDto(
                m.TenantId.Value, MembershipDto.From(m, query.StudioToday),
                m.IsUnlimited ? 0 : m.RemainingVisits + m.ConsumedVisits.Count,
                NotStarted: m.ValidFromDate > query.StudioToday,
                IsPaused: m.Status == MembershipStatus.Suspended,
                IsFinished: m.HasLapsedOn(query.StudioToday) || (!m.IsUnlimited && m.RemainingVisits <= 0),
                IsEnding: m.IsEndingForHolderOn(query.StudioToday),
                SourcePlanId: m.SourcePlanId,
                IsShared: m.IsShared,
                IsOwner: query.ClientIds.Contains(m.ClientId)))
            .ToList();

        return
        [
            .. rows.Where(r => !r.IsFinished && r.Membership.IsValidToday == true).OrderBy(r => r.Membership.ValidUntil).ThenBy(r => r.Membership.Id),
            .. rows.Where(r => !r.IsFinished && r.Membership.IsValidToday != true).OrderBy(r => r.Membership.ValidFrom).ThenBy(r => r.Membership.Id),
            .. rows.Where(r => r.IsFinished).OrderByDescending(r => r.Membership.ValidUntil).ThenBy(r => r.Membership.Id),
        ];
    }
}
