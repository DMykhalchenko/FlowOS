// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// #11695 — the studio's hall a practitioner's draft is meant for, before the draft is placed in it.
public readonly record struct PlannedLeasedHall(TenantId Studio, HallId Hall);
