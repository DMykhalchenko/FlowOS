// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;

namespace FlowOS.Web.Student;

/// <summary>What one class gave the person: only what changed.</summary>
public sealed record ClassCreditView(int? StreakWeeks, IReadOnlyList<CreditedBadgeView> Badges, IReadOnlyList<CreditedStepView>? Steps = null)
{
    public static ClassCreditView None { get; } = new(null, []);

    [JsonIgnore]
    public IReadOnlyList<CreditedStepView> StepList => Steps ?? [];

    [JsonIgnore]
    public bool IsEmpty => StreakWeeks is null && Badges.Count == 0 && StepList.Count == 0;
}
