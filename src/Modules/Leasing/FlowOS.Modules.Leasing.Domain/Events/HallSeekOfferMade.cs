// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// «Шукаю» kind 3 (D52-X63b, #12320): a host offered a hall to a teacher's request — the row in the teacher's «Потребує дії».
public sealed record HallSeekOfferMade(
    HallSeekOfferId OfferId,
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    DateTimeOffset OccurredAtUtc);
