// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Tenants;

// What a space is, in its owner's words (DEC-229 item 1, D16-S1). Descriptive only: no rule branches on it.
// Persisted by ordinal, so a new kind goes at the END and every value carries its number.
public enum PremisesKind
{
    Studio = 0,
    Hall = 1,
    Classroom = 2,
    Coworking = 3,
    Office = 4,
}
