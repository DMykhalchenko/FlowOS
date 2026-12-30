// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Android.Content.PM;
using Android.Content;
using Android.OS;
using FlowOS.App.DeepLinks;

namespace FlowOS.App;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "https", DataHost = ShellDeepLink.Host, AutoVerify = true)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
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
}
