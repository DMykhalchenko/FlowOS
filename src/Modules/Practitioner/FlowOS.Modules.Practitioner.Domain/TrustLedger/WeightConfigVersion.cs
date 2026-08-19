// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-027 forward-only weighting: every entry pins the config version it was priced under, so
// historical entries are provably never re-priced when multipliers later activate. e.g. "neutral-v1".
public readonly record struct WeightConfigVersion(string Value);
