// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Settings;

namespace FlowOS.App.PlatformServices;

// Android has no «denied for good» to read: it says whether notices are on, and whether a refused question may be put once more. Before the first question both say no, as after the last one, so the
// app remembers that it has asked.
public static class ShellNotificationRule
{
    public static DevicePushState StateOf(bool on, bool phoneAsks, bool asked, bool mayAskAgain) => (on, phoneAsks) switch
    {
        (true, _) => DevicePushState.On,
        (false, true) when !asked || mayAskAgain => DevicePushState.CanAsk,
        _ => DevicePushState.Denied,
    };
}
