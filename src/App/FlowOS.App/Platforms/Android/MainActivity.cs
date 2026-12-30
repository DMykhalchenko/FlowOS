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

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Added before the web view adds its own, so it is asked last: a step the web view can take back is still the web view's (#13839).
        _sheetBack = new SheetBack(IPlatformApplication.Current!.Services.GetRequiredService<ShellBack>());
        OnBackPressedDispatcher.AddCallback(_sheetBack);
        base.OnCreate(savedInstanceState);
        // The page is drawn behind the gesture bar; without this Android lays an opaque white strip there in both themes.
        // From 35 the system draws no bar of its own and the setter does nothing.
        if (OperatingSystem.IsAndroidVersionAtLeast(29) && !OperatingSystem.IsAndroidVersionAtLeast(35) && Window is { } window)
        {
            window.NavigationBarContrastEnforced = false;
            window.SetNavigationBarColor(Android.Graphics.Color.Transparent);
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
        base.OnDestroy();
    }

    // Enabled only while a sheet is open: otherwise the system plays its own way out of the app.
    private sealed class SheetBack : OnBackPressedCallback
    {
        private readonly ShellBack _back;

        public SheetBack(ShellBack back)
            : base(back.HasOpen)
        {
            _back = back;
            _back.Changed += Follow;
        }

        public override void HandleOnBackPressed() => _ = _back.CloseAsync();

        public void Leave()
        {
            _back.Changed -= Follow;
            Remove();
        }

        private void Follow() => MainThread.BeginInvokeOnMainThread(() => Enabled = _back.HasOpen);
    }
}
