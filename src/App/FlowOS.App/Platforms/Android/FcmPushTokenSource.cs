// SPDX-License-Identifier: Apache-2.0
using Android.Gms.Extensions;
using Firebase;
using Firebase.Messaging;
using FlowOS.App.PlatformServices;

namespace FlowOS.App;

// The device's FCM registration string (net11 3.7, #11872). A build without google-services.json has no Firebase app: every answer here is then «no token», and the shell
// runs with push off instead of failing at start.
internal sealed class FcmPushTokenSource : IShellPushTokenSource
{
    private static FcmPushTokenSource? s_current;

    public FcmPushTokenSource() => s_current = this;

    public event Action<string>? TokenChanged;

    public async Task<string?> GetTokenAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (Platform.AppContext is not { } context || FirebaseApp.GetApps(context).Count == 0)
                return null;

            // Workaround: the 126.0.2 binding marks getToken() «deprecated»; Firebase's own Java API does not, and it is the only way to read the token (#11872) — remove when the binding drops the mark.
#pragma warning disable CS0618
            var task = FirebaseMessaging.Instance.GetToken();
#pragma warning restore CS0618
            return (await task.AsAsync<Java.Lang.String>().ConfigureAwait(false))?.ToString();
        }
        catch (Java.Lang.Exception)
        {
            return null;
        }
    }

    // Called by the messaging service when the system hands out a new string.
    internal static void Publish(string token) => s_current?.TokenChanged?.Invoke(token);
}
