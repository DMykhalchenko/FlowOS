// SPDX-License-Identifier: Apache-2.0
using Android;
using AndroidX.Core.App;
using Firebase;
using FlowOS.App.PlatformServices;
using FlowOS.Web.Settings;

namespace FlowOS.App;

// The system asks from 33 on; before that notices are on until the person turns them off in the settings of the phone.
internal sealed class AndroidNotificationPermission(IShellKeyValueStore store) : IShellNotificationPermission
{
    private const string Asked = "notifications.asked";

    public DevicePushState Read()
    {
        if (Platform.AppContext is not { } context || FirebaseApp.GetApps(context).Count == 0)
            return DevicePushState.Unsupported;

        var asks = OperatingSystem.IsAndroidVersionAtLeast(33);
        return ShellNotificationRule.StateOf(
            NotificationManagerCompat.From(context)?.AreNotificationsEnabled() == true,
            asks,
            store.Get(Asked) is not null,
            asks && Platform.CurrentActivity is { } activity && ActivityCompat.ShouldShowRequestPermissionRationale(activity, Manifest.Permission.PostNotifications));
    }

    public async Task AskAsync()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
            return;

        await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>);
        store.Set(Asked, "1");
    }
}
