// SPDX-License-Identifier: Apache-2.0
using Android.App;
using Firebase.Messaging;

namespace FlowOS.App;

// The system's way to tell the app that the registration string changed (a reinstall, a restore, a rotation). It only passes the new string on; showing a message is the
// system's job for a background app, and the app's own display of one in the foreground is not part of this layer.
[Service(Exported = false)]
[IntentFilter(["com.google.firebase.MESSAGING_EVENT"])]
public sealed class FlowOSFirebaseMessagingService : FirebaseMessagingService
{
    // Workaround: the 126.0.2 binding marks onNewToken «deprecated»; Firebase's own Java API does not, and it is the only way to be told of a new token (#11872) — remove when the binding drops the mark.
#pragma warning disable CS0618, CS0672
    public override void OnNewToken(string token)
    {
        base.OnNewToken(token);
        FcmPushTokenSource.Publish(token);
    }
#pragma warning restore CS0618, CS0672
}
