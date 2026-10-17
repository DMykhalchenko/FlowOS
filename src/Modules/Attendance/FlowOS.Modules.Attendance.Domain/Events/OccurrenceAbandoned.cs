// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Events;

/// #3087 — the class did not happen, so the act is void.
///
/// Deliberately NOT "sealed with nobody present": that is a positive claim that the room was empty, and it
/// carries a presence proof, republishes attendance and can raise trust eligibilities. This carries none of
/// that, because there is nothing here to be true about.
public sealed record OccurrenceAbandoned(
    ActOccurrenceId OccurrenceId,
    SlotId SlotId,
    TenantId? TenantId,
    string ReasonCode,
    DateTimeOffset OccurredAtUtc);
