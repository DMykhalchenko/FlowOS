// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-354 / D52-X10 (#7673, R4) — «is this class confidential» is ONE function over the three things that can make it so, and every surface reads it here; none reads the taxonomy flag
// or the slot's switch on its own. The discipline default comes from the taxonomy, the audience default from the leader's sensitive audiences (D49-D12, R9), and the switch is the
// leader's own. Scheduling cannot read the first two (they live in Practitioner), so the composition root hands them over.
public static class ClassConfidentiality
{
    public static bool IsConfidential(bool disciplineDefault, bool audienceDefault, bool leaderSwitch)
        => disciplineDefault || audienceDefault || leaderSwitch;

    // D52-X10 Q3 — a public surface of a confidential class is one bit, «Є місця» / «Запис закрито», and no number. The seats a producer reports for such a class are the whole capacity while any seat is left and none when the
    // class is full, so what a view derives from them (capacity − seats = registered) is 0 or everyone, never a count of people.
    public static int SeatsToShow(bool confidential, int capacity, int seatsLeft)
        => confidential ? (seatsLeft > 0 ? capacity : 0) : seatsLeft;
}
