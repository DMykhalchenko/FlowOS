// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

/// <summary>
/// #7335 (DEC-403; D15-S9, D20-A1, DEC-247) — one person's own «Навчання» read: the streak of weeks, the last twelve weeks, and the badges
/// earned and not earned. A person is several subjects (their platform actor and a CRM client in every studio that knows them), so the
/// caller names all of them; nothing here ranks one person against another (D20-A2).
/// </summary>
/// <param name="Actor">The person — the signed-in actor, never an id taken from a request (D20-A2).</param>
/// <param name="ClientIds">Their CRM client in every studio that knows them (each studio's own subject for the same person). Only the
/// person's own rows are read.</param>
/// <param name="Places">The owners whose badge rules the person can earn — the studios where they are a client and the teachers whose plan
/// they are in. The owners of the classes they attended are added here, so the caller need not know them.</param>
public sealed record GetAchievementsOverviewQuery(PlatformActorId Actor, IReadOnlyCollection<Guid> ClientIds, IReadOnlyCollection<RewardOwner> Places)
{
    public IReadOnlyList<GamificationSubject> Subjects =>
        [GamificationSubject.OfActor(Actor), .. ClientIds.Where(id => id != Guid.Empty).Distinct().Select(GamificationSubject.OfClient)];
}

/// <summary>
/// <paramref name="HasVisits"/> is false for a person with no attended class at all: then there is no streak to show (the board draws the
/// number and the bars only when the read has something to say). <paramref name="LastWeeks"/> holds the visits of the last
/// <see cref="WeeklyStreak.Bars"/> weeks, oldest first, the running week last.
/// </summary>
public sealed record AchievementsOverviewDto(
    bool HasVisits,
    int StreakWeeks,
    IReadOnlyList<int> LastWeeks,
    IReadOnlyList<BadgeOverviewDto> Badges);

/// <summary>An earned badge carries the snapshot the grant took (a later edit of the rule never rewrites it) and when it was earned; a
/// badge not earned yet is an active badge rule of one of the person's places.</summary>
public sealed record BadgeOverviewDto(Guid RuleId, string Name, string IconKey, string? Description, bool Earned, DateTimeOffset? EarnedAt);

public sealed class GetAchievementsOverviewQueryHandler
{
    private readonly IAttendedVisitRepository _visits;
    private readonly IRewardGrantRepository _grants;
    private readonly IRewardRuleRepository _rules;
    private readonly IStreakTimeZone _zone;
    private readonly TimeProvider _clock;

    public GetAchievementsOverviewQueryHandler(
        IAttendedVisitRepository visits,
        IRewardGrantRepository grants,
        IRewardRuleRepository rules,
        IStreakTimeZone zone,
        TimeProvider clock)
    {
        _visits = visits;
        _grants = grants;
        _rules = rules;
        _zone = zone;
        _clock = clock;
    }

    public async Task<AchievementsOverviewDto> HandleAsync(GetAchievementsOverviewQuery query, CancellationToken cancellationToken)
    {
        var subjects = query.Subjects;

        // One query per subject: a person has a handful, and a (kind, id) pair list does not translate into one IN.
        var visits = new List<AttendedVisit>();
        var earned = new List<RewardGrant>();
        foreach (var subject in subjects)
        {
            visits.AddRange(await _visits.GetLiveBySubjectAsync(subject, cancellationToken).ConfigureAwait(false));
            earned.AddRange(await _grants.GetRuleBadgesAsync(subject, cancellationToken).ConfigureAwait(false));
        }

        var streak = WeeklyStreak.Of(visits.Select(v => v.AttendedAt), _zone.Zone, _clock.GetUtcNow());

        var badges = earned
            .Where(g => g.RuleId is not null && g.BadgeName is not null && g.BadgeIconKey is not null)
            .GroupBy(g => g.RuleId!.Value)
            .Select(g => g.OrderBy(x => x.GrantedAt).First())
            .OrderBy(g => g.GrantedAt)
            .Select(g => new BadgeOverviewDto(g.RuleId!.Value.Value, g.BadgeName!, g.BadgeIconKey!, g.BadgeDescription, Earned: true, g.GrantedAt))
            .ToList();

        var earnedRules = badges.Select(b => b.RuleId).ToHashSet();
        var places = query.Places.Where(p => !p.IsUnowned).Concat(visits.Select(v => v.Owner)).Distinct();
        foreach (var place in places)
        {
            var rules = await _rules.GetByOwnerAsync(place, includeInactive: false, cancellationToken).ConfigureAwait(false);
            badges.AddRange(rules
                .Where(r => r.Kind == RewardKind.Badge && !earnedRules.Contains(r.Id.Value))
                .OrderBy(r => r.CreatedAt)
                .Select(r => r.Badge is { } badge
                    ? new BadgeOverviewDto(r.Id.Value, badge.Name, badge.IconKey, badge.Description, Earned: false, EarnedAt: null)
                    : null)
                .OfType<BadgeOverviewDto>());
        }

        return new AchievementsOverviewDto(visits.Count > 0, streak.Weeks, streak.LastWeeks, badges);
    }
}
