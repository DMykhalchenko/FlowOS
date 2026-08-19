// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Messenger.Domain.Entities;

// Ordinal-persisted — append-only, values are never renumbered or reordered (AGENTS.md).
public enum MessengerPageConnectionStatus
{
    Connected = 1,
    Degraded = 2,
    Disconnected = 3,
}
