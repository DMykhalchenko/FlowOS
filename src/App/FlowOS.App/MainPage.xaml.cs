// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.DeepLinks;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.App;

public partial class MainPage : ContentPage
{
    // The address MAUI's BlazorWebView serves the app from; not a real host.
    private const string AppOriginHost = "0.0.0.0";

    public MainPage()
    {
        InitializeComponent();
        ShellLinks.Arrived += OnLinkArrived;
        ShellRoot.ReloadRequested += OnReloadRequested;
        blazorWebView.BlazorWebViewInitialized += (_, _) => OnLinkArrived();
        blazorWebView.UrlLoading += OnUrlLoading;
    }

    // Where a link in the page goes (the shell's IExternalNavigator): the app's own origin stays in the web view; the product's own host is routed inside the app,
    // as a link from outside would be; anything else opens in the system browser, never inside the app's view.
    private static void OnUrlLoading(object? sender, UrlLoadingEventArgs e)
    {
        if (e.Url.Host == AppOriginHost)
            return;

        if (ShellDeepLink.TryToRelative(e.Url.ToString()) is not null)
        {
            e.UrlLoadingStrategy = UrlLoadingStrategy.CancelLoad;
            ShellLinks.Offer(e.Url.ToString());
            return;
        }

        e.UrlLoadingStrategy = UrlLoadingStrategy.OpenExternally;
    }

    // The page is loaded afresh so the components are built in the language just chosen.
    private async void OnReloadRequested() =>
        await MainThread.InvokeOnMainThreadAsync(() =>
            blazorWebView.TryDispatchAsync(services =>
                services.GetRequiredService<NavigationManager>().Refresh(forceReload: true)));

    private async void OnLinkArrived()
    {
        if (ShellLinks.Take() is not { } relative)
            return;

        // The view may not be ready yet (a cold start): the link goes back and the initialised event takes it again.
        if (!await MainThread.InvokeOnMainThreadAsync(() => NavigateAsync(relative)))
            ShellLinks.Offer("https://" + ShellDeepLink.Host + relative);
    }

    // A deep link or a native control opens a page of the product: the web view's own services are the only place the router lives, so the call goes through
    // TryDispatchAsync onto its dispatcher (Microsoft's Hybrid guidance). Returns false when the view is not ready; the caller keeps the link and tries again.
    public Task<bool> NavigateAsync(string relativeUri) =>
        blazorWebView.TryDispatchAsync(services =>
            services.GetRequiredService<NavigationManager>().NavigateTo(relativeUri));
}
