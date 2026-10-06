// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #6978 / DEC-163 — deliberately carries NO link. Events are persisted as JSON in the outbox and consumed
// by calendar sync, Telegram announcements and others; the link must reach none of them. A consumer that
// wants to tell enrolled clients re-reads through the guarded join-link query.
public sealed record SlotMeetingLinkChanged(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc);
