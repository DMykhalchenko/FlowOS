// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Queries;

/// <summary>
/// #7392 (D20-T9, board ReflectDone) — what ONE attended class gave the person, for the screen «Зараховано» that follows the sheet «Як
/// пройшло?»: the streak of weeks when this class lengthened it, and the badges an owner's rule gave for this class. Only what changed
/// is returned; a class that changed nothing returns an empty answer and the screen is not shown. Presence only (D20-R7): nothing said
/// about the class is read.
/// </summary>
/// <param name="Actor">The signed-in person — never an id taken from a request (D20-A2).</param>
/// <param name="ClientIds">Their CRM client in every studio that knows them; only their own subjects are read.</param>
public sealed record GetClassCreditQuery(PlatformActorId Actor, IReadOnlyCollection<Guid> ClientIds, Guid OccurrenceId)
{
    public IReadOnlyList<GamificationSubject> Subjects =>
        [GamificationSubject.OfActor(Actor), .. ClientIds.Where(id => id != Guid.Empty).Distinct().Select(GamificationSubject.OfClient)];
}

/// <param name="StreakWeeks">The streak in weeks after this class, set only when the class made it longer (its week was a new one).</param>
public sealed record ClassCreditDto(int? StreakWeeks, IReadOnlyList<CreditedBadgeDto> Badges)
{
    public static ClassCreditDto None { get; } = new(null, []);

    public bool IsEmpty => StreakWeeks is null && Badges.Count == 0;
}

public sealed record CreditedBadgeDto(string Name, string IconKey, string? Description);

public sealed class GetClassCreditQueryHandler
{
    private readonly IAttendedVisitRepository _visits;
    private readonly IRewardGrantRepository _grants;
    private readonly IStreakTimeZone _zone;
    private readonly TimeProvider _clock;

    public GetClassCreditQueryHandler(IAttendedVisitRepository visits, IRewardGrantRepository grants, IStreakTimeZone zone, TimeProvider clock)
    {
        _visits = visits;
        _grants = grants;
        _zone = zone;
        _clock = clock;
    }

    public async Task<ClassCreditDto> HandleAsync(GetClassCreditQuery query, CancellationToken cancellationToken)
    {
        var all = new List<AttendedVisit>();
        var badges = new List<RewardGrant>();
        var classPrefix = $"occurrence:{query.OccurrenceId}:";
        foreach (var subject in query.Subjects)
        {
            all.AddRange(await _visits.GetLiveBySubjectAsync(subject, cancellationToken).ConfigureAwait(false));
            badges.AddRange((await _grants.GetRuleBadgesAsync(subject, cancellationToken).ConfigureAwait(false))
                .Where(g => g.Source.StartsWith(classPrefix, StringComparison.Ordinal) && g.BadgeName is not null && g.BadgeIconKey is not null));
        }

        // A class the person was not credited for (not present, voided, not yet recorded) gives nothing.
        if (!all.Any(v => v.OccurrenceId == query.OccurrenceId))
            return ClassCreditDto.None;

        var now = _clock.GetUtcNow();
        var with = WeeklyStreak.Of(all.Select(v => v.AttendedAt), _zone.Zone, now).Weeks;
        var without = WeeklyStreak.Of(all.Where(v => v.OccurrenceId != query.OccurrenceId).Select(v => v.AttendedAt), _zone.Zone, now).Weeks;

        return new ClassCreditDto(
            with > without ? with : null,
            [.. badges.OrderBy(g => g.GrantedAt).Select(g => new CreditedBadgeDto(g.BadgeName!, g.BadgeIconKey!, g.BadgeDescription))]);
    }
}
