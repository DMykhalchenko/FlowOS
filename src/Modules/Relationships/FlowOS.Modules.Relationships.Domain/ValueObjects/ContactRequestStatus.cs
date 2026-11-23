// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Stored by NAME, and the partial unique index of the «one open request per asker and person» rule filters on these names, so a rename is a migration. Append-only, numbers written out: DEC-422 leaves open whether an
// ask expires or the asker withdraws it, and either would be a value added AFTER Declined, never between.
public enum ContactRequestStatus
{
    Open = 0,
    Opened = 1,
    Declined = 2,
}
