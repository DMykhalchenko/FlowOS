// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Signed additive base contributed by one act. The non-negative balance floor (invariant 5) is
// applied on aggregation, not here — a single delta may be negative.
public readonly record struct TrustDelta(decimal Value);
