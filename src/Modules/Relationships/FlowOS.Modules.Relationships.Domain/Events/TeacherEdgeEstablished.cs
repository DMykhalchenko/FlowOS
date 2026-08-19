// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

public sealed record TeacherEdgeEstablished(
    TeacherStudentEdgeId EdgeId,
    PlatformActorId TeacherId,
    PlatformActorId StudentId,
    DateTimeOffset OccurredAtUtc);
