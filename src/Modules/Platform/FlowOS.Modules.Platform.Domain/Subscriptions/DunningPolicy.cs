// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The dunning schedule the caller hands to Subscription.RecordChargeFailure (#3212). Billing POLICY the
// aggregate does not own — it only counts and transitions; this says how many failures are tolerated and how
// long to wait before each retry. Owner ruling 2026-07-22: MaxAttempts=3, RetryDelays=[+1d, +3d] (suspend on
// the 3rd failure; the earlier +7d was dropped as unreachable once suspend lands on the 3rd).
//
// RetryDelays[i] is the wait armed AFTER failure i+1 (0-based), so it must hold at least MaxAttempts-1 entries
// (the final failure suspends and needs no retry). RecordChargeFailure enforces that.
public sealed record DunningPolicy(int MaxAttempts, IReadOnlyList<TimeSpan> RetryDelays);
