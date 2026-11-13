// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Application.Queries;
using FlowOS.Modules.Gamification.Application.Rewards;
using FlowOS.Modules.Gamification.Domain.Aggregates;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Application.Commands;

/// <summary>
/// #7398 (DEC-248 item 8) — the students present at one sealed class, as its owner's subjects. The composition root reads the class from
/// Attendance and its owner from Scheduling and sends the whole present set every time — on the seal and on every later change of presence —
/// so the ledger is reconciled to it rather than told a delta, and a redelivery or a reordering of the messages lands on the same state.
/// </summary>
public sealed record ReconcileAttendedVisitsCommand(
    RewardOwner Owner,
    Guid OccurrenceId,
    DateTimeOffset AttendedAt,
    IReadOnlyCollection<GamificationSubject> Present);

/// <summary>
/// Records a visit for every present subject (reinstating one a correction had voided), voids the visit of anyone no longer present, and then,
/// for every present subject, issues what attending gives: the achievements <see cref="AchievementType.FirstAttendance"/> and
/// <see cref="AchievementType.TenAttendances"/>, and the owner's «N attendances» rules.
/// </summary>
/// <remarks>
/// <para>A rule counts the subject's live visits to the owner's classes held from the moment the rule was created, and fires once its threshold
/// is reached — <b>once per (rule, person)</b>, never again (DEC-369 addendum A, the owner's words). The award's source is therefore the rule's
/// and not the class's (<see cref="AttendanceSources.ForRule"/>): keyed by the class, the N+1st visit would give the reward a second time.</para>
/// <para>An achievement is held per (tenant, subject), so it counts every live visit under that scope, whichever owner's class it was.</para>
/// <para>Nothing given is taken back when a visit is voided (DEC-369 item 3).</para>
/// </remarks>
public sealed class ReconcileAttendedVisitsHandler
{
    public const int TenAttendancesThreshold = 10;
    private const string Reason = "attendances";

    private readonly IAttendedVisitRepository _visits;
    private readonly IRewardRuleSource _rules;
    private readonly RuleRewardGiver _giver;
    private readonly UnlockAchievementHandler _achievements;
    private readonly TimeProvider _clock;

    public ReconcileAttendedVisitsHandler(
        IAttendedVisitRepository visits,
        IRewardRuleSource rules,
        RuleRewardGiver giver,
        UnlockAchievementHandler achievements,
        TimeProvider clock)
    {
        _visits = visits;
        _rules = rules;
        _giver = giver;
        _achievements = achievements;
        _clock = clock;
    }

    public async Task HandleAsync(ReconcileAttendedVisitsCommand command, CancellationToken cancellationToken)
    {
        var present = command.Present.Distinct().ToList();
        foreach (var subject in present)
            subject.EnsureTenantPairing(command.Owner.TenantId);

        await GamificationConflict.RunAsync(() => ReconcileLedgerAsync(command, present, cancellationToken)).ConfigureAwait(false);

        if (present.Count == 0)
            return;

        var rules = await _rules.GetRulesAsync(command.Owner, RewardTrigger.Attendances, cancellationToken).ConfigureAwait(false);

        foreach (var subject in present)
        {
            await UnlockAchievementsAsync(command, subject, cancellationToken).ConfigureAwait(false);
            await FireRulesAsync(command.Owner, subject, rules, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task ReconcileLedgerAsync(ReconcileAttendedVisitsCommand command, IReadOnlyList<GamificationSubject> present, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        // Keyed by subject alone: a subject names its tenant (a client one studio's, an actor none), so one class holds one visit per subject.
        var recorded = (await _visits.GetByOccurrenceAsync(command.OccurrenceId, cancellationToken).ConfigureAwait(false))
            .ToDictionary(v => v.Subject);

        foreach (var subject in present)
        {
            if (recorded.TryGetValue(subject, out var visit))
            {
                // The class changed hands after the visit was recorded: the visit follows the class.
                visit.MoveToOwner(command.Owner);
                visit.Reinstate();
            }
            else
                await _visits.AddAsync(AttendedVisit.Record(command.Owner, subject, command.OccurrenceId, command.AttendedAt, now), cancellationToken).ConfigureAwait(false);
        }

        foreach (var (subject, visit) in recorded)
        {
            if (!present.Contains(subject))
                visit.Void(now);
        }

        await _visits.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task UnlockAchievementsAsync(ReconcileAttendedVisitsCommand command, GamificationSubject subject, CancellationToken cancellationToken)
    {
        var tenantId = command.Owner.TenantId;
        var count = await _visits.CountLiveAsync(tenantId, subject, cancellationToken).ConfigureAwait(false);
        var triggerRef = AttendedVisit.SourceOf(command.OccurrenceId, subject);

        if (count >= 1)
            await _achievements.HandleAsync(new UnlockAchievementCommand(tenantId, subject, AchievementType.FirstAttendance, triggerRef), cancellationToken).ConfigureAwait(false);
        if (count >= TenAttendancesThreshold)
            await _achievements.HandleAsync(new UnlockAchievementCommand(tenantId, subject, AchievementType.TenAttendances, triggerRef), cancellationToken).ConfigureAwait(false);
    }

    private async Task FireRulesAsync(RewardOwner owner, GamificationSubject subject, IReadOnlyList<ResolvedRewardRule> rules, CancellationToken cancellationToken)
    {
        if (rules.Count == 0)
            return;

        var attendedAt = await _visits.GetAttendedAtAsync(owner, subject, cancellationToken).ConfigureAwait(false);

        foreach (var rule in rules)
        {
            var counted = rule.CountsFrom is { } from ? attendedAt.Count(at => at >= from) : attendedAt.Count;
            if (counted < rule.Threshold)
                continue;

            await _giver.GiveAsync(owner.TenantId, subject, rule, AttendanceSources.ForRule(rule), Reason, cancellationToken).ConfigureAwait(false);
        }
    }
}
