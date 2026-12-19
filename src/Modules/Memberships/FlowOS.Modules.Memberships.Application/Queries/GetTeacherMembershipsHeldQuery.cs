// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Application.Queries;

public sealed record GetTeacherMembershipsHeldQuery(PlatformActorId StudentId, DateOnly Today);

/// <summary>#12916 — one membership a teacher gave this person (sold, or an activated gift), with the aggregate's answers for the day.</summary>
public sealed record HeldTeacherMembershipDto(
    Guid MembershipId,
    PlatformActorId TeacherId,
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
    PlanScope Scope);

public sealed class GetTeacherMembershipsHeldQueryHandler
{
    private readonly ITeacherMembershipRepository _repository;

    public GetTeacherMembershipsHeldQueryHandler(ITeacherMembershipRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<HeldTeacherMembershipDto>> HandleAsync(GetTeacherMembershipsHeldQuery query, CancellationToken cancellationToken)
    {
        var held = await _repository.GetHeldByAsync(query.StudentId, cancellationToken).ConfigureAwait(false);

        return [.. held.Select(m => new HeldTeacherMembershipDto(
            m.Id.Value,
            m.ActorId,
            m.PlanName,
            m.RemainingVisits,
            m.IsUnlimited ? 0 : m.RemainingVisits + m.ConsumedVisits.Count,
            m.IsUnlimited,
            m.Status.ToString(),
            m.ValidFrom,
            m.ValidUntil,
            IsCurrent: m.IsValidOn(query.Today),
            IsExpiring: m.IsEndingForHolderOn(query.Today),
            HasLapsed: m.HasLapsedOn(query.Today),
            NotStarted: DateOnly.FromDateTime(m.ValidFrom.UtcDateTime) > query.Today,
            IsPaused: m.Status == MembershipStatus.Suspended,
            IsFinished: m.HasLapsedOn(query.Today) || (!m.IsUnlimited && m.RemainingVisits <= 0),
            m.Scope))];
    }
}
