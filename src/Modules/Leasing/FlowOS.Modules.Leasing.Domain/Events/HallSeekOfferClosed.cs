// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Modules.Leasing.Domain.Events;

// «Шукаю» kind 3 (D52-X63b, #12320): the offer ended without an answer (the request was booked through another offer) — its row closes as one nobody answered.
public sealed record HallSeekOfferClosed(
    HallSeekOfferId OfferId,
    HallSeekRequestId RequestId,
    PlatformActorId TeacherActorId,
    DateTimeOffset OccurredAtUtc);
