// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// «Шукаю зал» (D52-X63x (4), #12375): the teacher's request was answered by a booking, through an offer or straight from the match row — the «зал підійшов» row of «Потребує дії» is done.
public sealed record HallSeekRequestBooked(
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    DateTimeOffset OccurredAtUtc);
