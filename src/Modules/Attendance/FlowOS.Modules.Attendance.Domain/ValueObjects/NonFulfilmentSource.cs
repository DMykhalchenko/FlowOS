// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// #3155 — WHY a part is NotFulfilled, because that governs whether a participant may later overturn it by
// self-attestation (owner ruling, Danylo 2026-07-21). Until now the timeout path and the host's roster
// no-show both went through MarkNotFulfilled with RecordedBy=default, so they were indistinguishable — yet
// they are constitutionally different: a Timeout non-fulfilment is the ABSENCE of a confirmation (DEC-040:
// a recorded fact, not a judgment), which a post-seal self-attestation may supply; a Host non-fulfilment
// (roster no-show or arbiter HostResolve) is the host's word (#3088 host-as-arbiter), which a participant
// may NOT overturn. A SelfDeclared non-fulfilment is the participant's own «I was not there».
public enum NonFulfilmentSource
{
    // The class sealed without this part being confirmed (OccurrenceTimeoutService / ResolvePending). The
    // only source a post-seal self-attestation may raise back to Present.
    Timeout = 0,

    // The host recorded it — a roster no-show or an arbiter resolution. Final; the host's word stands.
    Host = 1,

    // The participant declared their own absence (SelfAttestAbsent). Their word, not this correction path's.
    SelfDeclared = 2,
}
