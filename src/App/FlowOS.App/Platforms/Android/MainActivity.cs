// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content.PM;
using Android.Content;
using Android.OS;
using AndroidX.Activity;
using FlowOS.App.DeepLinks;
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "https", DataHost = ShellDeepLink.Host, AutoVerify = true)]
public class MainActivity : MauiAppCompatActivity
{
    private SheetBack? _sheetBack;
    private SheetBack? _columnBack;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Added before the web view adds its own, so it is asked last: a step the web view can take back is still the web view's (#13839).
        _sheetBack = new SheetBack(IPlatformApplication.Current!.Services.GetRequiredService<ShellBack>(), OnBackPressedDispatcher, first: false);
        _columnBack = new SheetBack(IPlatformApplication.Current!.Services.GetRequiredService<ShellColumnBack>(), OnBackPressedDispatcher, first: true);
        base.OnCreate(savedInstanceState);
        // The page is drawn behind the gesture bar; without this Android lays an opaque white strip there in both themes.
        // From 35 the system draws no bar of its own and the setter does nothing.
        if (OperatingSystem.IsAndroidVersionAtLeast(29) && !OperatingSystem.IsAndroidVersionAtLeast(35) && Window is { } window)
        {
            window.NavigationBarContrastEnforced = false;
            window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
            // The theme's own colour is read once, at the start: after a switch of the theme in the app the top strip kept the old one (#13890).
            window.SetStatusBarColor(Android.Graphics.Color.Transparent);
        }

        ShellLinks.Offer(Intent?.DataString);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        ShellLinks.Offer(intent?.DataString);
    }

    protected override void OnDestroy()
    {
        _sheetBack?.Leave();
        _sheetBack = null;
        _columnBack?.Leave();
        _columnBack = null;
        base.OnDestroy();
    }

    // Enabled only while something is open: otherwise the system plays its own way out of the app. The one added last is asked first, so one that goes before the web view is added again as it opens.
    private sealed class SheetBack : OnBackPressedCallback
    {
        private readonly ShellBack _back;
        private readonly OnBackPressedDispatcher _dispatcher;
        private readonly bool _first;

        public SheetBack(ShellBack back, OnBackPressedDispatcher dispatcher, bool first)
            : base(back.HasOpen)
        {
            _back = back;
            _dispatcher = dispatcher;
            _first = first;
            _back.Changed += Follow;
            _dispatcher.AddCallback(this);
        }

        public override void HandleOnBackPressed() => _ = _back.CloseAsync();

        public void Leave()
        {
            _back.Changed -= Follow;
            Remove();
        }

        private void Follow() => MainThread.BeginInvokeOnMainThread(() =>
        {
            Enabled = _back.HasOpen;
            if (!Enabled || !_first)
                return;

            Remove();
            _dispatcher.AddCallback(this);
        });
    }
}
