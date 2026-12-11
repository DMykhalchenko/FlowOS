// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.ValueObjects;

namespace FlowOS.Modules.Memberships.Domain.Events;

// #12666 — a teacher's sale of their own abonement, with no Order (owner 11.12, option c).
public sealed record TeacherMembershipSaleCancelled(PlatformActorId TeacherId, PlatformActorId StudentId, TeacherMembershipSaleId SaleId, DateTimeOffset OccurredAt);
