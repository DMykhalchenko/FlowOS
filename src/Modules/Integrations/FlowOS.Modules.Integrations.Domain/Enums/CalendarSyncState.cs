// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Enums;

// TRC-INT-005/TRC-GOOGLE-CALENDAR-001 (#4408) — per-session sync status against the studio's Google
// Calendar. Persisted by ORDINAL (AGENTS.md's append-only-enum rule): a new value goes at the end,
// values are never reordered or renumbered, matching this module's sibling IntegrationStatus enum.
public enum CalendarSyncState
{
    Pending = 0,
    Synced = 1,
    Failed = 2,
    Deleted = 3,

    // #4439 — terminal, distinct from Failed: a record whose retry sweep has exhausted
    // TenantCalendarSyncRecord.MaxAttempts. Failed alone conflated "will be retried" with "gave up",
    // so an operator reading the state column could not tell them apart.
    Abandoned = 4,
}
