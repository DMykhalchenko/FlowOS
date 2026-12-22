// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState) => new(new MainPage()) { Title = "FlowOS" };
}
