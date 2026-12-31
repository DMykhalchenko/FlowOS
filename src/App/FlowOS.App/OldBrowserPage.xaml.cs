// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.App;

// Shown instead of MainPage when the phone's web view cannot draw the app (#13981). The words and the mark are the library's component written out once as plain HTML: nothing here needs a script.
// After the update Android itself ends a process that has the old web view loaded, so the next opening starts afresh and asks again.
public sealed partial class OldBrowserPage : ContentPage
{
    private readonly IServiceProvider _services;
    private readonly string _package;

    public OldBrowserPage(IServiceProvider services, string package)
    {
        _services = services;
        _package = package;
        InitializeComponent();
        Application.Current!.RequestedThemeChanged += OnThemeChanged;
        _ = DrawAsync();
    }

    public void Leave() => Application.Current!.RequestedThemeChanged -= OnThemeChanged;

    private void OnThemeChanged(object? sender, AppThemeChangedEventArgs e) => _ = DrawAsync();

    private async Task DrawAsync()
    {
        await using var renderer = new HtmlRenderer(_services, _services.GetRequiredService<ILoggerFactory>());
        var body = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var drawn = await renderer.RenderComponentAsync<AppOldBrowser>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { [nameof(AppOldBrowser.UpdateAddress)] = ShellWebView.StoreAddress(_package) }));
            return drawn.ToHtmlString();
        });
        var html = ShellWebView.Document(body, _services.GetRequiredService<ShellCulture>().Language, Application.Current!.RequestedTheme == AppTheme.Dark);
        Dispatcher.Dispatch(() => view.Source = new HtmlWebViewSource { Html = html });
    }

    // The one link of the page: the store's app, or its page in the browser on a phone without the store.
    private async void OnNavigating(object? sender, WebNavigatingEventArgs e)
    {
        if (e.Url != ShellWebView.StoreAddress(_package))
            return;

        e.Cancel = true;
        try
        {
            if (!await Launcher.Default.TryOpenAsync(ShellWebView.StoreAppAddress(_package)))
                await Launcher.Default.OpenAsync(e.Url);
        }
        catch (Exception ex)
        {
            _services.GetRequiredService<ILogger<OldBrowserPage>>().LogWarning(ex, "The store's page of the web view did not open.");
        }
    }
}
