// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record SessionInterestRequested(
    SessionInterestRequestId RequestId,
    PlatformActorId StudentId,
    // Null for an open request («Усім викладачам», #12147 layer 2b): no addressee, and only When.
    PlatformActorId? PractitionerId,
    RequestedWindow? Window,
    SessionFormat Format,
    string? Note,
    Guid? StudioHintId,
    DateTimeOffset OccurredAtUtc,
    string? Discipline = null,
    // #12147 layer 2a — nullable, so an outbox row written before them still reads.
    SeekWhen? When = null,
    SeekPlace? Place = null,
    SeekLevel? Level = null,
    DateTimeOffset? ExpiresAtUtc = null);
