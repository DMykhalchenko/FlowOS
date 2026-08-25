// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// TRC-PRACTITIONER-CALENDAR-002/TRC-GOOGLE-CALENDAR-001 (#4432). Practitioner-local twin of
// FlowOS.Modules.Integrations.Domain.Enums.CalendarSyncState — the module dependency graph carries no
// Practitioner -> Integrations edge, so the Integrations-module enum cannot be reused without adding one.
// Persisted by ORDINAL (AGENTS.md's append-only-enum rule): a new value goes at the end, values are
// never reordered or renumbered.
public enum CalendarSyncState
{
    Pending = 0,
    Synced = 1,
    Failed = 2,
    Deleted = 3,
}
