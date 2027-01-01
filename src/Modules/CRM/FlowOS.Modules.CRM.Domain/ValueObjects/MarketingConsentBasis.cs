// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Domain.ValueObjects;

// DEC-457 (#14021): the switch is on by default, so «it was on» is two different facts. TurnedOn is the person's own act (art. 10 part 2 of the Law 675-VIII, consent); LeftOn is a
// switch they did not touch (part 3: messages while the person can refuse further ones) and is never called a consent. Persisted by number inside the jsonb: append only.
public enum MarketingConsentBasis
{
    TurnedOn = 1,

    LeftOn = 2,
}
