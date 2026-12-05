// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

public sealed record SessionInterestRequestDto(
    Guid Id,
    PlatformActorId StudentId,
    PlatformActorId PractitionerId,
    DateTimeOffset? WindowStartsAt,
    SessionFormat Format,
    string? Note,
    Guid? StudioHintId,
    RequestStatus Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    Guid? LinkedSessionId = null,
    string? Discipline = null,
    SeekWhen When = default)
{
    // Addressed requests only: an open one has no addressee, and its own list is «Мої запити». A «Шукаю» request has no date
    // (D52-X63l), only When.
    public static SessionInterestRequestDto From(SessionInterestRequest request) => new(
        request.Id.Value,
        request.StudentId,
        request.PractitionerId ?? throw new InvalidOperationException("relationships.interest_request_not_addressed"),
        request.Window?.StartsAt,
        request.Format,
        request.Note,
        request.StudioHintId,
        request.Status,
        request.RequestedAtUtc,
        request.ResolvedAtUtc,
        request.LinkedSessionId,
        request.Discipline,
        request.When);
}
