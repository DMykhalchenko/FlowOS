// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-354 / D52-X10 (#7673, R4) — «is this class confidential» is ONE function over the three things that can make it so, and every surface reads it here; none reads the taxonomy flag
// or the slot's switch on its own. The discipline default comes from the taxonomy, the audience default from the leader's sensitive audiences (D49-D12, R9), and the switch is the
// leader's own. Scheduling cannot read the first two (they live in Practitioner), so the composition root hands them over.
public static class ClassConfidentiality
{
    public static bool IsConfidential(bool disciplineDefault, bool audienceDefault, bool leaderSwitch)
        => disciplineDefault || audienceDefault || leaderSwitch;
}
