// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Notifications.Domain.Events;

// A person set their quiet-hours window (#2861). Like the platform preference it sits beside, it carries no
// TenantId — quiet hours belong to the PERSON, in every studio and in none.
public sealed record PlatformQuietHoursUpdated(
    PlatformActorId ActorId,
    bool IsEnabled,
    TimeOnly Start,
    TimeOnly End,
    string TimeZoneId);
