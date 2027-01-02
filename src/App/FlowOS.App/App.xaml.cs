// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

public partial class App : Application
{
    private readonly IServiceProvider _services;
    private readonly ShellBrowser _browser;
    private readonly ShellLiveSignals _live;
    private readonly ShellConnection _connection;

    public App(IServiceProvider services)
    {
        _services = services;
        _browser = services.GetRequiredService<ShellBrowser>();
        _live = services.GetRequiredService<ShellLiveSignals>();
        _connection = services.GetRequiredService<ShellConnection>();
        InitializeComponent();
        ShellThemePreference.Apply(this);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
#if ANDROID
        if (Platforms.Android.InstalledWebView.TooOldPackage() is { } package)
        {
            var old = new OldBrowserPage(_services, package);
            var only = new Window(old) { Title = "FlowOS" };
            only.Destroying += (_, _) => old.Leave();
            return only;
        }
#endif

        var page = new MainPage();
        var window = new Window(page) { Title = "FlowOS" };
        window.Destroying += (_, _) => page.Leave();
        window.Created += (_, _) => _live.ToFront();
        window.Stopped += (_, _) => _live.ToBack();
        window.Resumed += (_, _) =>
        {
            _connection.Check();
            _live.ToFront();
            _browser.Resumed();
        };
        return window;
    }
}
