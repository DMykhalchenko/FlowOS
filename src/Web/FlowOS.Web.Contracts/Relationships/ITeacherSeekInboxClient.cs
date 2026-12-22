// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// What a teacher reads of a space's request: the space by name and place, and the terms. «Попит · N» is the count the host gave, if any.
public sealed record TeacherSeekOfferDto(
    Guid RequestId, string SpaceName, string? Area, string Discipline, SessionFormat Format, SeekWhen When,
    TeacherSeekArrangement Arrangement, int? DemandCount);

// Where a teacher goes after «Відгукнутися»: the conversation with the space that asked (#12156 layer 5b, board ChatSeekResponse).
public sealed record TeacherSeekAnswerDto(Guid SpaceId, string Discipline);

// «Шукаю», kind 2 (D52-X63c, #12156 layer 4, board SpaceSeekTeacherSheet): the teacher's side of one request. ADR-0014: each operation resolves its handlers from a fresh child scope.
public interface ITeacherSeekInboxClient
{
    // Null when the request is gone, closed, not for this teacher, or already answered by them.
    Task<TeacherSeekOfferDto?> GetAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);

    Task<TeacherSeekAnswerDto> RespondAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);

    Task DismissAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);
}
