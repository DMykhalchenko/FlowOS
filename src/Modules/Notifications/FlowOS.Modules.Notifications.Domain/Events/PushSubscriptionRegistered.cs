// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Domain.Events;

// #7454 — a person's device subscribed to Web Push. No studio: the subscription belongs to the person (IPlatformOwned). No consumer today;
// it exists so the aggregate follows the module's IHasDomainEvents convention and a later reader (a count, an audit) has the fact.
public sealed record PushSubscriptionRegistered(PushSubscriptionId SubscriptionId, PlatformActorId ActorId, DateTimeOffset RegisteredAtUtc);
