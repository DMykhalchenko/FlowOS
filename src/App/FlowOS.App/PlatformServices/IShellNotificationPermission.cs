// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Settings;

namespace FlowOS.App.PlatformServices;

// What this phone says about notices of the app, and the one way the app has to ask for them (#13890).
public interface IShellNotificationPermission
{
    DevicePushState Read();

    // Shows the system's own question; when it is no longer asked, the state after it says so.
    Task AskAsync();
}
