// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

public sealed record HallSeekRequestPublished(
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    string CitySlug,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc);
