// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Relationships.Application.Queries;

// A teacher's outgoing edge, projected for the «Нові учні» feed (newest first).
public sealed record RecentStudentEdge(PlatformActorId StudentId, DateTimeOffset EstablishedAt);
