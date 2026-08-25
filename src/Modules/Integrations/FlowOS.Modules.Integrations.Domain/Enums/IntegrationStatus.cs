// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Domain.Enums;

public enum IntegrationStatus
{
    Pending = 0,
    Active = 1,
    Inactive = 2,
    Error = 3,
    // Appended, never reorder existing values — this enum is persisted by ordinal (AGENTS.md).
    // Degraded = the connection itself is fine; the most recent capability-level sync attempt failed
    // and is retrying asynchronously. Distinct from Error (the connection is broken).
    Degraded = 4,
}
