// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

// Where the device's push registration string comes from: Firebase Cloud Messaging on Android (net11 3.7, #11872).
public interface IShellPushTokenSource
{
    // The registration string of FCM, or null when this build has no Firebase configuration or the device cannot give one now. Never throws for that.
    Task<string?> GetTokenAsync(CancellationToken cancellationToken);

    // Raised when the operating system hands out a new string (a reinstall, a restore, a rotation): the old one is dead.
    event Action<string>? TokenChanged;
}
