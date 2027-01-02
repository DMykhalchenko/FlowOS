// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.PlatformServices;

internal sealed class DeviceNetwork : IShellNetwork
{
    public DeviceNetwork() => Connectivity.Current.ConnectivityChanged += (_, _) => Changed?.Invoke();

    public bool IsGone => Connectivity.Current.NetworkAccess == NetworkAccess.None;

    public event Action? Changed;
}
