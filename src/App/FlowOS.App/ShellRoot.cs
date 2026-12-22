// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App;

// A request to start the app's root again: a language change is read when the components are built, so the page is loaded afresh. The page that owns the web view answers it.
internal static class ShellRoot
{
    public static event Action? ReloadRequested;

    public static void RequestReload() => ReloadRequested?.Invoke();
}
