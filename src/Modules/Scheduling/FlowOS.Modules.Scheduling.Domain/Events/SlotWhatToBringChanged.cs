// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #13151 — carries no text: the pass is rebuilt from the class when it is next fetched. Its consumer is the Wallet pass, never a notification (DEC-274 item 5).
public sealed record SlotWhatToBringChanged(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset OccurredAtUtc);
