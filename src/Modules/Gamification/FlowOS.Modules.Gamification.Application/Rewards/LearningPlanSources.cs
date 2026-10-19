// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// The correlation key of every award and reversal a learning plan raises (#6571, DEC-248 D20-R8). A key is the enrollment's
/// (or the step's) own id, never a bare label: Gamification's uniqueness is per (tenant, subject, source), so a fixed label
/// would collide with every other award of that subject. The keys are distinct by construction from the attendance consumer's
/// <c>occurrence:&lt;id&gt;:&lt;subject&gt;</c>, so a step completed by the automatic «Зараховано» and a class attended never
/// award twice for the same fact.
/// </summary>
public static class LearningPlanSources
{
    private const string ReversalPrefix = "reversal:";

    public static string Enrolled(Guid enrollmentId) => $"enrolled:{enrollmentId}";

    public static string Step(Guid enrollmentId, Guid stepId) => $"step:{enrollmentId}:{stepId}";

    public static string PlanCompleted(Guid enrollmentId) => $"completed:{enrollmentId}";

    // A reversal is linked to the entry it undoes, so a withdrawal that is delivered twice reverses it once.
    public static string Reversal(string originalSource) => ReversalPrefix + originalSource;

    public static bool IsReversal(string source) => source.StartsWith(ReversalPrefix, StringComparison.Ordinal);

    // Every award an enrollment can have raised. «step:<id>:» ends in a separator so no other enrollment's id can match.
    public static IReadOnlyList<string> PrefixesOf(Guid enrollmentId) =>
        [Enrolled(enrollmentId), PlanCompleted(enrollmentId), $"step:{enrollmentId}:"];
}
