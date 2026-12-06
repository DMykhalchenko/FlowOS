// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// «Як працюватимемо» of a space's request for a teacher (D52-X63c): how the teacher and the space would work together. It names no
// money terms. Persisted as a STRING, so the numbers carry no storage meaning; they start at 1 so that no value is default.
public enum TeacherSeekArrangement
{
    InSchedule = 1,
    HallRent = 2,
    Discuss = 3,
}
