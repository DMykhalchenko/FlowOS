// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.PlatformServices;
using Microsoft.JSInterop;

namespace FlowOS.App.PlatformServices;

// The theme in force: the person's choice, else what the system says now. The web echoes back what the person last resolved.
public sealed class ShellThemePreference : IThemePreference
{
    public string Current => Name(Application.Current?.RequestedTheme ?? AppInfo.Current.RequestedTheme);

    // The native half of wwwroot/js/theme.js: the page has repainted itself, and the choice is kept and put on the application, so the bars of the system follow.
    [JSInvokable]
    public static Task SetTheme(string theme) => MainThread.InvokeOnMainThreadAsync(() =>
    {
        if (Application.Current is not { } app)
            return;

        IPlatformApplication.Current!.Services.GetRequiredService<ShellThemeChoice>().Choose(theme, Name(app.PlatformAppTheme));
        Apply(app);
    });

    public static void Apply(Application app) =>
        app.UserAppTheme = IPlatformApplication.Current!.Services.GetRequiredService<ShellThemeChoice>().Chosen switch
        {
            ShellThemeChoice.Light => AppTheme.Light,
            ShellThemeChoice.Dark => AppTheme.Dark,
            _ => AppTheme.Unspecified,
        };

    private static string Name(AppTheme theme) => theme == AppTheme.Dark ? ShellThemeChoice.Dark : ShellThemeChoice.Light;
}
