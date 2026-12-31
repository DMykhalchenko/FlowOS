// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.App.Auth;
using FlowOS.App.DeepLinks;
using FlowOS.App.PlatformServices;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebView;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.App;

public partial class MainPage : ContentPage
{
    private bool _restoring;
    private bool _restored;

    public MainPage()
    {
        InitializeComponent();
        ShellLinks.Arrived += OnLinkArrived;
        ShellRoot.ReloadRequested += OnReloadRequested;
        blazorWebView.BlazorWebViewInitialized += (_, _) => OnViewInitialized();
        blazorWebView.UrlLoading += OnUrlLoading;
    }

    // «Back» on the first screen closes the window and leaves the process: the next window has its own page, and this one, still listening, would take its links into a view that is gone (#13836).
    public void Leave()
    {
        ShellLinks.Arrived -= OnLinkArrived;
        ShellRoot.ReloadRequested -= OnReloadRequested;
        Services().GetRequiredService<ShellBack>().Forget();
        Services().GetRequiredService<ShellColumnBack>().Forget();
    }

    // Where a link in the page goes (the shell's IExternalNavigator): the app's own origin stays in the web view; the product's own host is routed inside the app,
    // as a link from outside would be; anything else opens in the system browser, never inside the app's view. The view itself says what its own origin is (it offers to open that
    // in place): the address is MAUI's to change, and a copy of it here sent the app's own pages to the browser (#11873).
    private static void OnUrlLoading(object? sender, UrlLoadingEventArgs e)
    {
        if (e.UrlLoadingStrategy == UrlLoadingStrategy.OpenInWebView)
            return;

        if (ShellDeepLink.TryToRelative(e.Url.ToString()) is not null)
        {
            e.UrlLoadingStrategy = UrlLoadingStrategy.CancelLoad;
            ShellLinks.Offer(e.Url.ToString());
            return;
        }

        e.UrlLoadingStrategy = UrlLoadingStrategy.OpenExternally;
    }

    // The page is loaded afresh so the components are built in the language just chosen. The culture flows with an asynchronous call and what such a call sets is undone when it
    // returns, so the language is applied from the thread's own queue and by a method that is not async: from the handler of the key the page came back in the old one (#13842).
    private void OnReloadRequested() => Dispatcher.Dispatch(() =>
    {
        Services().GetRequiredService<ShellCulture>().Apply(CultureInfo.CurrentCulture);
        _ = ReloadAsync();
    });

    private Task ReloadAsync() =>
        blazorWebView.TryDispatchAsync(services => services.GetRequiredService<NavigationManager>().Refresh(forceReload: true));

    private async void OnLinkArrived()
    {
        // The link waits until the launch knows who the person is and the router is drawn; whichever comes last calls here again.
        if (!_restored || !ShellLinks.RouterReady || ShellLinks.Take() is not { } link)
            return;

        // The sign-in's answer is a link of the product's host too: it goes to the session, not to the router.
        if (await Services().GetRequiredService<ShellSession>().TryHandleLinkAsync(new Uri(link), CancellationToken.None))
            return;

        // The view may be closing under the call: the link goes back and waits for the next one.
        if (ShellDeepLink.TryToRelative(link) is not { } relative || !await MainThread.InvokeOnMainThreadAsync(() => NavigateAsync(relative)))
            ShellLinks.PutBack(link);
    }

    // A launch asks the server whether the person who signed in last time still is (net11 3.6); once, when the web view is first ready.
    private async void OnViewInitialized()
    {
        if (!_restoring)
        {
            _restoring = true;
            await Services().GetRequiredService<ShellSession>().RestoreAsync(CancellationToken.None);
            _restored = true;
        }

        OnLinkArrived();
    }

    private static IServiceProvider Services() => IPlatformApplication.Current!.Services;

    // A deep link or a native control opens a page of the product: the web view's own services are the only place the router lives, so the call goes through
    // TryDispatchAsync onto its dispatcher (Microsoft's Hybrid guidance). Returns false when the view is not ready; the caller keeps the link and tries again.
    public Task<bool> NavigateAsync(string relativeUri) =>
        blazorWebView.TryDispatchAsync(services =>
            services.GetRequiredService<NavigationManager>().NavigateTo(relativeUri));
}
