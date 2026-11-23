// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// The reason is free text sent to a person who owes the asker nothing and is copied into the outbox payload: bounded by ContactRequest.MaxReasonLength.
public sealed record ContactAsked(
    ContactRequestId RequestId,
    PlatformActorId StudentId,
    ContactAskerRef Asker,
    PlatformActorId RequestedBy,
    string? Reason,
    DateTimeOffset OccurredAtUtc);
