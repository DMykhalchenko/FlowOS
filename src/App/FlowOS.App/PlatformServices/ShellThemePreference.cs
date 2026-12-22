// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.PlatformServices;

namespace FlowOS.App.PlatformServices;

// The device's own theme: the web echoes back what the person last resolved, the shell reads what the system says now.
public sealed class ShellThemePreference : IThemePreference
{
    public string Current => AppInfo.Current.RequestedTheme == AppTheme.Dark ? "dark" : "light";
}
