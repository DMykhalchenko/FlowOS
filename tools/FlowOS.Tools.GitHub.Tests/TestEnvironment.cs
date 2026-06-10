using System.Runtime.CompilerServices;

namespace FlowOS.Tools.GitHub.Tests;

internal static class TestEnvironment
{
    // Suppress real OS desktop notifications during the test run — the daemon/CI notification paths
    // call the shared DesktopNotifier, and a test must never pop a toast on the developer's machine.
    [ModuleInitializer]
    public static void Init()
        => Environment.SetEnvironmentVariable("FLOWOS_NO_DESKTOP_NOTIFY", "1");
}
