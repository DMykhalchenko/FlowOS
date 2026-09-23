// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Events;

// #5975, action A / DEC-137 §7. Consumed by every module holding a person reference — #6090-6095 register
// their own IOutboxEventHandler for this type to re-point the retired account's records onto the survivor,
// idempotently, since delivery is at-least-once. Carries no raw phone, email or Telegram id (DEC-137 §7).
public sealed record PlatformAccountsMerged(
    Guid SurvivorAccountId, Guid RetiredAccountId, Guid MergeId, PlatformActorId OperatorId, DateTimeOffset OccurredAtUtc);
