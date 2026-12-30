// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Runtime;

namespace FlowOS.App;

// A debug build may talk to a stand on the developer's machine over http (FlowOsShellHost); a Release build is https only.
#if DEBUG
[Application(UsesCleartextTraffic = true)]
#else
[Application]
#endif
public class MainApplication : MauiApplication
{
    public MainApplication(IntPtr handle, JniHandleOwnership ownership)
        : base(handle, ownership)
    {
    }

    protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
}
