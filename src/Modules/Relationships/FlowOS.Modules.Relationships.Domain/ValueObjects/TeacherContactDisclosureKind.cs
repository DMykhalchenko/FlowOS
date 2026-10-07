// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// DEC-153 piece 1, DEC-170 — what a student currently discloses, DERIVED from which of the two stored
// contacts is set (no longer persisted). As an argument to SetTeacherContactDisclosure it names the
// channel being written (Phone/Email) or None to clear both; Both is only ever a result. Numbers stay
// explicit and append-only: the enum was persisted by ordinal until DEC-170.
public enum TeacherContactDisclosureKind
{
    None = 0,
    Phone = 1,
    Email = 2,
    Both = 3,
}
