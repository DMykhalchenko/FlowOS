// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Persisted as a STRING; numbers are written out per the append-only enum rule.
public enum TeacherStudentInvitationStatus
{
    Pending = 0,
    Accepted = 1,
    Revoked = 2,
}
