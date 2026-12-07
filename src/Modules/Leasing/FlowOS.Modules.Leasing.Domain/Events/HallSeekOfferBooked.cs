// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// «Шукаю» kind 3 (D52-X63b, #12320): the teacher booked the offer — its row is done.
public sealed record HallSeekOfferBooked(
    HallSeekOfferId OfferId,
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    DateTimeOffset OccurredAtUtc);
