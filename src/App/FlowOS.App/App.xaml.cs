// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

public partial class App : Application
{
    private readonly ShellBrowser _browser;

    internal App(ShellBrowser browser)
    {
        _browser = browser;
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var window = new Window(new MainPage()) { Title = "FlowOS" };
        window.Resumed += (_, _) => _browser.Resumed();
        return window;
    }
}
