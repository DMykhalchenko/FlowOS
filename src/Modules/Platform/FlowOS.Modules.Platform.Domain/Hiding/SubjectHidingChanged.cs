// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Hiding;

// DEC-139 §3/§7 — raised on EVERY change of either source, carrying the effective level recomputed from both.
// Version increases by one per change of one actor, so a consumer ignores a version at or below the one it
// already holds and an at-least-once redelivery or an out-of-order arrival cannot resurrect a hidden person.
// No reason: the layer records who set which source and when, and the audit trail carries the reason (§9).
public sealed record SubjectHidingChanged(
    PlatformActorId ActorId,
    HidingLevel Level,
    long Version,
    DateTimeOffset OccurredAtUtc);
