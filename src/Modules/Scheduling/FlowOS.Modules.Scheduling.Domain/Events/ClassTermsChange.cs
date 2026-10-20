// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.Events;

// #8129 — which of the three TERMS a booked person agreed to moved in one edit of a class. Serialised into the outbox as a number, so it is append-only and
// every value is written out: a new term takes the next power of two, an existing one is never renumbered.
[Flags]
public enum ClassTermsChange
{
    None = 0,
    Time = 1,
    Place = 2,
    Price = 4,
}
