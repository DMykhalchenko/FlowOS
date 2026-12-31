// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

public partial class App : Application
{
    private readonly ShellBrowser _browser;
    private readonly ShellLiveSignals _live;

    public App(IServiceProvider services)
    {
        _browser = services.GetRequiredService<ShellBrowser>();
        _live = services.GetRequiredService<ShellLiveSignals>();
        InitializeComponent();
        ShellThemePreference.Apply(this);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new MainPage();
        var window = new Window(page) { Title = "FlowOS" };
        window.Destroying += (_, _) => page.Leave();
        window.Created += (_, _) => _live.ToFront();
        window.Stopped += (_, _) => _live.ToBack();
        window.Resumed += (_, _) =>
        {
            _live.ToFront();
            _browser.Resumed();
        };
        return window;
    }
}
