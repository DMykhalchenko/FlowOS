// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// «Шукаю» kind 3 (D52-X63b, #12320): the teacher declined the offer — its row is put away and the request stays open.
public sealed record HallSeekOfferDeclined(
    HallSeekOfferId OfferId,
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    DateTimeOffset OccurredAtUtc);
