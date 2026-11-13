// SPDX-License-Identifier: Apache-2.0

namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// The source of an award made by an «N attendances» rule (#7398). The unique key of an award is (tenant, subject, source), so a source that
/// names only the rule gives the reward once per (rule, person) — the owner's ruling (DEC-369 addendum A) — however many visits follow.
/// A default rule (none exists for this trigger today) would have no id and would fire once per person under the plain label.
/// </summary>
public static class AttendanceSources
{
    private const string Fact = "attendances";

    public static string ForRule(ResolvedRewardRule rule) =>
        rule.RuleId is { } ruleId ? LearningPlanSources.ForRule(Fact, ruleId) : Fact;
}
