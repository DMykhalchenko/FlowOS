// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// The channel a contact switch or an override names (DEC-391, DEC-283): Phone or Email. None and Both are not channels — an argument
// that names them is refused — and stay in the enum only because stored numbers and callers still use the type. Numbers stay explicit
// and append-only (the enum was persisted by ordinal until DEC-170).
public enum TeacherContactDisclosureKind
{
    None = 0,
    Phone = 1,
    Email = 2,
    Both = 3,
}
