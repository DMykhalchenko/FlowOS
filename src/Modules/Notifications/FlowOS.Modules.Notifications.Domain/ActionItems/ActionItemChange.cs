// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Travels in an outbox payload by ORDINAL: append-only, numbers written out (AGENTS.md → Code Conventions).
public enum ActionItemChange
{
    Opened = 0,
    Resolved = 1,
    Expired = 2,
}
