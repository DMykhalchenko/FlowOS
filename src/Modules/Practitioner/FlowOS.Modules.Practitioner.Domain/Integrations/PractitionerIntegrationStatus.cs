// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Integrations;

// Ordinal-persisted, append-only — see AGENTS.md Code Conventions. Matches the state diagram in
// docs/architecture/domain/integration-ownership-blueprint.md exactly; do not reorder.
public enum PractitionerIntegrationStatus
{
    Disconnected = 0,
    Connecting = 1,
    Connected = 2,
    Syncing = 3,
    Degraded = 4,
    Failed = 5,
}
