// SPDX-License-Identifier: Apache-2.0
using FlowOS.App.PlatformServices;

namespace FlowOS.App.Auth;

// The id of this install under «My devices»: made once and kept, so signing in again on the same device is the same device. It is not secret and not a hardware id.
internal static class ShellDeviceId
{
    private const string Key = "flowos.device.id";

    public static string GetOrCreate(IShellKeyValueStore store)
    {
        if (store.Get(Key) is { Length: > 0 } existing)
            return existing;

        var created = Guid.NewGuid().ToString("N");
        store.Set(Key, created);
        return created;
    }
}
