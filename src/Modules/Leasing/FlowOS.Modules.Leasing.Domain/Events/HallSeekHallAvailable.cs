// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// The teacher is told, once for this request, that a hall fitting it exists. Carries the hall's id and never its tenant: the teacher's side holds no tenant key.
public sealed record HallSeekHallAvailable(
    HallSeekNoticeId NoticeId,
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    Guid HallId,
    HallSeekNoticeTrigger Trigger,
    DateTimeOffset OccurredAtUtc);
