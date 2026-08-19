// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// Student revokes the teacher's inbound channel-right (RES-009 privacy keystone).
// Must stop notification delivery for this teacher → student pair.
public sealed record RelationshipChannelRevoked(
    TeacherStudentEdgeId EdgeId,
    PlatformActorId TeacherId,
    PlatformActorId StudentId,
    DateTimeOffset OccurredAtUtc);
