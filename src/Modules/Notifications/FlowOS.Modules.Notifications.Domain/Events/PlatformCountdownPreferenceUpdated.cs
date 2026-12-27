// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Taxonomy;

namespace FlowOS.Modules.Notifications.Domain.Events;

// A person set their countdown threshold (#7371). No TenantId: the setting belongs to the person.
public sealed record PlatformCountdownPreferenceUpdated(PlatformActorId ActorId, CountdownThreshold Threshold);
