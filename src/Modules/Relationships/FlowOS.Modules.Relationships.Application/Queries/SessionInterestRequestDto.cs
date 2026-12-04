// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record SessionInterestRequestDto(
    Guid Id,
    PlatformActorId StudentId,
    PlatformActorId PractitionerId,
    DateTimeOffset WindowStartsAt,
    SessionFormat Format,
    string? Note,
    Guid? StudioHintId,
    RequestStatus Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    Guid? LinkedSessionId = null,
    string? Discipline = null)
{
    public static SessionInterestRequestDto From(SessionInterestRequest request) => new(
        request.Id.Value,
        request.StudentId,
        request.PractitionerId,
        request.Window.StartsAt,
        request.Format,
        request.Note,
        request.StudioHintId,
        request.Status,
        request.RequestedAtUtc,
        request.ResolvedAtUtc,
        request.LinkedSessionId,
        request.Discipline);
}
