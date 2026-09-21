// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// Why an operator locked an account (DEC-141). It decides what the PERSON is told: a Violation carries the
// operator's reason and the support contact; a Compromise is neutral and carries no detail. Persisted as
// its NAME (a string column), so the numbers below are documentation and renaming is the only hazard —
// but they are written out anyway, because an enum that changes storage kind one day must not renumber.
public enum AccountLockKind
{
    Violation = 0,
    Compromise = 1
}
