// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Gamification.Domain.Aggregates;

namespace FlowOS.Modules.Gamification.Application.Queries;

// ClientId keeps its name in the wire shape (the «Досягнення» cell is retired by S4); it carries the subject's
// id, which is a CRM client's id for every row a studio can read.
public sealed record AchievementDto(Guid Id, Guid ClientId, string Type, bool IsUnlocked, DateTimeOffset? UnlockedAt)
{
    public static AchievementDto From(Achievement a) =>
        new(a.Id.Value, a.Subject.Id, a.Type.ToString(), a.IsUnlocked, a.UnlockedAt);
}
