// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #5887 — the lifecycle of a Monobank callback whose payee's credential could not be resolved at
// delivery time (see QueuedMonobankCallback). No ordering between the three terminal values, and
// this set will grow before it shrinks, so it is persisted as a STRING, not by ordinal — same
// reasoning as ConnectionOwnerKind. New values still go at the END: a string column is not a
// general exemption from the outbox's own ordinal serialisation of enums elsewhere.
public enum QueuedCallbackStatus
{
    Pending,
    Replayed,
    Expired,
    VerificationFailed,
}
