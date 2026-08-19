// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// How a provider prices a newcomer's trial class (#3239 / Epic #3237). Persisted by ORDINAL, so this is
// append-only and values carry their number explicitly: a new mode goes at the END (inserting one would
// silently relabel stored rows). Free charges 0 (collapses to the studio's free-class flow); Discounted
// charges a provider-set reduced price (applied in Feature B — this slice stores it but does not yet charge it).
public enum TrialPricingMode
{
    Free = 0,
    Discounted = 1,
}
