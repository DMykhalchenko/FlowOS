// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// Persisted by ORDINAL: append-only, numbers written out (AGENTS.md → Code Conventions).
public enum ActionItemStatus
{
    Open = 0,
    Done = 1,
    Expired = 2,

    // The person answered «no»: the request was refused, not granted (#13205).
    Declined = 3,
}
