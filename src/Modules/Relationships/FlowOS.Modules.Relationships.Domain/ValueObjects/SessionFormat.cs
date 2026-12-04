// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// What the student asks for when proposing a session (#6768, owner decision 3 on #6763). A plain value on
// purpose: it says nothing about WHO the request is addressed to, so proposing a teacher to a studio (and the
// reverse), planned later, can add an addressee without reshaping this.
//
// Persisted as a STRING (SessionInterestRequestConfiguration), so the numbers carry no storage meaning. They
// start at 1 so that no real format is default(SessionFormat): OptionPicker reads a default value as "nothing
// chosen", and a zero-valued member would render as an unselected control.
public enum SessionFormat
{
    Individual = 1,
    Group = 2,

    // «Онлайн» of the «Шукаю» form (D52-X63): online is a format, not a place (board SeekFormGeneral), so a request of this format
    // carries no SeekPlace. Appended; the addressed sheet (D52-X29) does not offer it.
    Online = 3,
}
