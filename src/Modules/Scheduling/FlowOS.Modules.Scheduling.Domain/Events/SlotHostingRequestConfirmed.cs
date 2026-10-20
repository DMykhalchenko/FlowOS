// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// The studio confirmed the request; the published slot (PublishedSlotId) now exists in the studio's tenant. The
// teacher is told the outcome from this (a NotificationRequest with an actor: recipient), and the studio's
// ActionItem is resolved.
public sealed record SlotHostingRequestConfirmed(
    SlotHostingRequestId RequestId,
    TenantId TenantId,
    PlatformActorId RequesterActorId,
    ScheduleSlotId PublishedSlotId,
    DateTimeOffset OccurredAt);
