// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §5 — a device session ended. Raised with the row that ends it. The reuse of a spent refresh token is the theft signal, so the reason
// is on the event for whoever audits or tells the person.
public sealed record DeviceSessionRevoked(PlatformActorId ActorId, Guid SessionId, DeviceSessionRevokeReason Reason, DateTimeOffset OccurredAt);
