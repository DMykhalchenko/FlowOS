// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.App;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
    }

    // A deep link or a native control opens a page of the product: the web view's own services are the only place the router lives, so the call goes through
    // TryDispatchAsync onto its dispatcher (Microsoft's Hybrid guidance). Returns false when the view is not ready; the caller keeps the link and tries again.
    public Task<bool> NavigateAsync(string relativeUri) =>
        blazorWebView.TryDispatchAsync(services =>
            services.GetRequiredService<NavigationManager>().NavigateTo(relativeUri));
}
