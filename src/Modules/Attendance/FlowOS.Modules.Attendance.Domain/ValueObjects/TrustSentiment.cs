// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// The participant's direction-only trust choice after a sealed act (T3). Two members only —
// "neutral" is the ABSENCE of a signal (no command issued), never a stored value.
// Magnitude/sign stay system-priced downstream; pre-community the multiplier is forced neutral
// (INV-TRUST-008), so this records intent without moving any balance.
public enum TrustSentiment
{
    Strengthened = 0,
    Weakened = 1,
}
