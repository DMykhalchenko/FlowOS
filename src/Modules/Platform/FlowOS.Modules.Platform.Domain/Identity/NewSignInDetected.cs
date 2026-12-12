// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// #12717 / DEC-337 item 5 — a successful sign-in from a device that carried no «known device» mark while the account had other devices on record.
// Raised with the row that records the device, so it exists iff the row does; the person is told by a subscriber of the outbox (the next layer).
public sealed record NewSignInDetected(PlatformActorId ActorId, string DeviceLabel, SignInWay Way, DateTimeOffset OccurredAt);
