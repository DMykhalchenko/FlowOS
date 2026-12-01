// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Stored by NAME, and the partial unique index of the «one open request per asker and person» rule filters on these names, so a rename is a migration. Append-only, numbers written out: An ask nobody answers
// expires after ContactRequest.ExpiresAfter (owner, D52-X7a): Expired was added AFTER Declined, never between. There is no withdrawal.
public enum ContactRequestStatus
{
    Open = 0,
    Opened = 1,
    Declined = 2,
    Expired = 3,
}
