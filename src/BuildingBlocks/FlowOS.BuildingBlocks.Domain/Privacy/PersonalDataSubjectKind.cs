// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Privacy;

// Persisted as a STRING by the projection that reads it (#4618), so neither the order of these members
// nor their numbering reaches the database.
public enum PersonalDataSubjectKind
{
    // A tenant-local CRM client. Only meaningful together with the tenant that owns the row — a
    // ClientId is unique inside a tenant, not across the platform.
    Client,

    // A platform actor, with no tenant at all (DEC-003).
    Actor,
}
