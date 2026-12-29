// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Shell;

// #13722 — «the signed-in person's name or photo was just changed on this circuit». Scoped, one per circuit (as NotificationReadSignal):
// the layout reads the account once, so without it the rail and «Меню» keep the old face until a full page load.
public sealed class ShellAccountSignal
{
    public event Action? Changed;

    public void Raise() => Changed?.Invoke();
}
