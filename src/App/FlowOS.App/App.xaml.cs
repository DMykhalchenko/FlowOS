// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

public partial class App : Application
{
    private readonly ShellBrowser _browser;

    public App(ShellBrowser browser)
    {
        _browser = browser;
        InitializeComponent();
        ShellThemePreference.Apply(this);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var page = new MainPage();
        var window = new Window(page) { Title = "FlowOS" };
        window.Destroying += (_, _) => page.Leave();
        window.Resumed += (_, _) => _browser.Resumed();
        return window;
    }
}
