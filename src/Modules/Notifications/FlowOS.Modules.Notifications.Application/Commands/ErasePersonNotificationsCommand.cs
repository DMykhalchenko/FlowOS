// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Notifications.Application.Commands;

// #8685, data-retention.md → Notifications ruling. A person's account was deleted: what Notifications holds of them goes.
public sealed record ErasePersonNotificationsCommand(PlatformActorId ActorId);
