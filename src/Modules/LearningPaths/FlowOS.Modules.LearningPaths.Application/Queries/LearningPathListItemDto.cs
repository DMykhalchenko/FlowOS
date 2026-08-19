// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.Aggregates;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

public sealed record LearningPathListItemDto(
    Guid Id, string Slug, string Title, string Status, int StepCount,
    DateTimeOffset? PublishedAt, DateTimeOffset UpdatedAt)
{
    public static LearningPathListItemDto From(LearningPath p) => new(
        p.Id.Value, p.Slug, p.Title, p.Status.ToString(),
        p.Steps.Count, p.PublishedAt, p.UpdatedAt);
}
