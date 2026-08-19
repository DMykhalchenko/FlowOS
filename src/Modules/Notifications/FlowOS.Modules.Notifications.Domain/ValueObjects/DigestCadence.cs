// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// How often a person's digest-eligible notifications are batched and delivered (#2862). Backed from 1 so a
// defaulted 0 is never a valid cadence; Off is the explicit "no digest — deliver individually" state.
public enum DigestCadence
{
    // No digest: eligible notifications deliver individually, as they do today.
    Off = 1,

    // Batch eligible notifications and deliver them together once a day.
    Daily = 2
}
