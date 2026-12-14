// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #12603 (D52-X88) — a gift order ended with no gift: the teacher cancelled it, or seven days passed (Lapsed). A confirmed order raises TeacherMembershipGiftIssued instead.
public sealed record TeacherGiftOrderClosed(
    PlatformActorId TeacherId, PlatformActorId Buyer, TeacherGiftOrderId OrderId, bool Lapsed, DateTimeOffset OccurredAt);
