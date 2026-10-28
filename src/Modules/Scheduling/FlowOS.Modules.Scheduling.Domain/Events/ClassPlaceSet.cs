// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Domain.Events;

// #8950 / INV-SCH-020 — the owner gave a class with no studio its place (an address or a point on the map). It closes the «додайте адресу заняття» item of
// that class. Raised only for a class that is open to the people: a draft is not yet a class the feed knows. Nullable tenant like every class event (#4952).
public sealed record ClassPlaceSet(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    DateTimeOffset SetAtUtc);
