// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// Persisted as a STRING (TeacherSeekRequestConfiguration), and the partial unique index filters on the literal «Open».
public enum TeacherSeekRequestStatus
{
    Open = 1,
    Withdrawn = 2,
    Expired = 3,
}
