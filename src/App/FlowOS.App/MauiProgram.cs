// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.PlatformServices;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.Logging;

namespace FlowOS.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddAuthorizationCore();
        builder.Services.AddSingleton<ExternalAuthStateProvider>();
        builder.Services.AddSingleton<AuthenticationStateProvider>(sp => sp.GetRequiredService<ExternalAuthStateProvider>());

        // The platform seams of the UI library (net11 3.5): what the web gets from the request, the cookie and the document, the shell gets from the device.
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<IShellKeyValueStore, PreferencesKeyValueStore>();
        builder.Services.AddSingleton<ShellCookieJar>();
        builder.Services.AddSingleton<ShellRequestContext>();
        builder.Services.AddSingleton<IRequestContext>(sp => sp.GetRequiredService<ShellRequestContext>());
        builder.Services.AddSingleton<IClientStorage>(sp => sp.GetRequiredService<ShellRequestContext>());
        builder.Services.AddSingleton<IThemePreference, ShellThemePreference>();
        builder.Services.AddSingleton<IReleaseFlagGate, ShellReleaseFlagGate>();

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
