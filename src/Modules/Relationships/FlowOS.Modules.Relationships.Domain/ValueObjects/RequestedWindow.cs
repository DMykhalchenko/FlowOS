// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// TRC-INTEREST-001 — a single candidate day/time, not a recurrence. Whether it is still in the future is a
// question about a moment, so the aggregate asks it (INV-REL-009) with the clock it is handed.
public readonly record struct RequestedWindow(DateTimeOffset StartsAt);
