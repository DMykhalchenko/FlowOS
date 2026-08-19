// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// A person set their digest cadence (#2862). Tenant-agnostic, like the quiet-hours and platform-preference
// events it sits beside — the cadence belongs to the person, in every studio and in none.
public sealed record PlatformDigestPreferenceUpdated(PlatformActorId ActorId, DigestCadence Cadence);
