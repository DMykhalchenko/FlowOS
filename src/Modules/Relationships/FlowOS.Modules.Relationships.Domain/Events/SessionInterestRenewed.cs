// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Events;

// «Подовжити на 30 днів» (D52-X63a, #12147 layer 2a): the request stays open until ExpiresAtUtc.
public sealed record SessionInterestRenewed(
    SessionInterestRequestId RequestId,
    PlatformActorId StudentId,
    DateTimeOffset ExpiresAtUtc,
    DateTimeOffset OccurredAtUtc,
    // The days after a duplicate was merged into the request (D52-X63e); null for a plain «Подовжити».
    SeekDays? Days = null);
