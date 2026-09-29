// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// DEC-153 piece 1 — persisted by ORDINAL (append-only, explicit numbers): a new value goes at the
// end, never inserted between existing ones (see AGENTS.md → Code Conventions).
public enum TeacherContactDisclosureKind
{
    None = 0,
    Phone = 1,
    Email = 2,
}
