// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// Which service delivers to the native shell's device (net11 3.7, #11872). Persisted by NAME, so a value is added at the end and never renamed in place.
public enum DevicePushTokenProvider
{
    Fcm,
    Apns,
}
