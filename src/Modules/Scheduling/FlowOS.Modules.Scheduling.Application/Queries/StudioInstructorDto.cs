// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record StudioInstructorDto(Guid Id, string DisplayName, Guid? LinkedActorId, string? AvatarUrl = null, string? Phone = null, bool ShowOnPublicPage = false)
{
    public static StudioInstructorDto From(StudioInstructor instructor) => new(
        instructor.Id.Value,
        instructor.DisplayName,
        instructor.LinkedActorId?.Value,
        instructor.AvatarUrl,
        instructor.Phone,
        instructor.ShowOnPublicPage);
}
